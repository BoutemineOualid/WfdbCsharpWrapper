using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WfdbCsharpWrapper
{
    /// <summary>
    /// Stages signal samples and publishes a single-segment WFDB record.
    /// </summary>
    internal sealed class SignalFileWriter : IDisposable
    {
        private readonly string recordName;
        private readonly string outputRecordPath;
        private readonly string headerPath;
        private readonly string stagedSuffix;
        private readonly string stagedHeaderPath;
        private OutputFile[] outputFiles = [];
        private string scratchDirectory;
        private string nativeRecordPath;
        private int[] frame;
        private int frameCount;
        private bool disposed;

        private sealed record OutputFile(string NativeName, string ScratchPath, string StagedPath, string Destination);

        internal SignalFileWriter(string recordPath)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(recordPath);
            string fullPath = Path.GetFullPath(recordPath);
            recordName = Path.GetFileName(fullPath);
            if (recordName.Length == 0 || recordName.Length > Record.MaxRecordNameLength)
                throw new ArgumentException($"Specify a record name of 1 to {Record.MaxRecordNameLength} characters.", nameof(recordPath));
            foreach (char character in recordName)
                if (!char.IsAsciiLetterOrDigit(character) && character != '_')
                    throw new ArgumentException("Use only ASCII letters, digits, and underscores in the record name.", nameof(recordPath));

            outputRecordPath = fullPath;
            headerPath = fullPath + ".hea";
            if (!Directory.Exists(Path.GetDirectoryName(fullPath)))
                throw new DirectoryNotFoundException("The output directory must already exist.");
            if (File.Exists(fullPath + ".dat") || File.Exists(headerPath))
                throw new IOException("A signal or header file already exists for this record.");

            stagedSuffix = $".{Guid.NewGuid():N}.tmp";
            stagedHeaderPath = headerPath + stagedSuffix;
        }

        internal void EnsureConfigurable()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (frameCount > 0)
                throw new InvalidOperationException("The first frame freezes the record layout and sampling frequency.");
        }

        internal static void ValidateMetadata(Signal signal)
        {
            if (!double.IsFinite(signal.Gain.Value) || signal.Gain.Value < 0)
                throw new ArgumentException("Signal gain must be finite and nonnegative.", nameof(signal));
            foreach (char character in signal.Units ?? string.Empty)
                if (character is < '!' or > '~' or '/')
                    throw new ArgumentException("Signal units must be a single printable ASCII token without slashes.", nameof(signal));
            foreach (char character in signal.Description ?? string.Empty)
                if (character is < ' ' or > '~')
                    throw new ArgumentException("Signal descriptions must contain printable ASCII characters.", nameof(signal));
        }

        internal static (int Resolution, int Minimum, int Maximum) GetFormatInfo(SignalStorageFormat format)
        {
            return format switch
            {
                SignalStorageFormat.Sf8Bit => (12, int.MinValue, int.MaxValue),
                SignalStorageFormat.Sf80Bit => (8, sbyte.MinValue, sbyte.MaxValue),
                SignalStorageFormat.Sf310Bit or SignalStorageFormat.Sf311Bit => (10, -512, 511),
                SignalStorageFormat.Sf212Bit => (12, -2048, 2047),
                SignalStorageFormat.Sf16Bit or SignalStorageFormat.Sf61Bit or SignalStorageFormat.Sf160Bit
                    => (16, short.MinValue, short.MaxValue),
                SignalStorageFormat.Sf24Bit => (24, -8_388_608, 8_388_607),
                SignalStorageFormat.Sf32Bit => (32, int.MinValue, int.MaxValue),
                _ => throw new NotSupportedException($"Writing signal format {(int)format} is unsupported.")
            };
        }

        internal void WriteFrame(ReadOnlySpan<int> samples, IReadOnlyList<Signal> signals)
        {
            lock (PInvoke.SignalOutputLock)
                WriteFrameCore(samples, signals);
        }

        private void WriteFrameCore(ReadOnlySpan<int> samples, IReadOnlyList<Signal> signals)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            int channelCount = signals.Count;
            if (channelCount == 0)
                throw new InvalidOperationException("Add at least one signal before writing a frame.");
            int frameWidth = frame?.Length ?? Record.GetFrameWidth(signals);
            if (samples.Length != frameWidth)
                throw new ArgumentException($"Supply exactly {frameWidth} samples in channel order.", nameof(samples));
            if (frameCount == int.MaxValue)
                throw new InvalidOperationException("The record has reached the maximum supported frame count.");

            int offset = 0;
            foreach (var signal in signals)
            {
                int end = offset + signal.SamplesPerFrame;
                if (signal.Format == SignalStorageFormat.Sf8Bit)
                    ValidateFormat8Samples(samples, offset, end);
                else if (signal.Format != SignalStorageFormat.Sf32Bit)
                    ValidateAmplitudeSamples(samples, offset, end, signal.Format);
                offset = end;
            }

            if (frame == null)
                PInvoke.EnsureManagedSignalOutputAvailable();
            try
            {
                if (frame == null)
                    StartNativeOutput(signals, frameWidth);
                EnsureNativeOutputIsOpen();
                samples.CopyTo(frame);
                if (PInvoke.PutVectorNative(frame) != channelCount)
                    throw NativeWriteError("writing a signal frame");
            }
            catch
            {
                Dispose();
                throw;
            }
            frameCount++;
        }

        private void ValidateFormat8Samples(ReadOnlySpan<int> samples, int start, int end)
        {
            // The first sample initializes the channel. Later frames continue from the last
            // sample of that channel in the previous successfully written frame.
            int previous = frame == null ? samples[start] : frame[end - 1];
            for (int index = start; index < end; index++)
            {
                int sample = samples[index];
                if (sample == Sample.InvalidSampleAduValue)
                    throw new ArgumentOutOfRangeException(nameof(samples), $"Sample {index} is missing. Format 8 has no missing-sample marker.");

                long difference = (long)sample - previous;
                if (difference is < sbyte.MinValue or > sbyte.MaxValue)
                    throw new ArgumentOutOfRangeException(nameof(samples), $"Sample {index} differs from the previous sample on its channel by {difference}. Format 8 allows differences from -128 to 127.");

                previous = sample;
            }
        }

        private static void ValidateAmplitudeSamples(ReadOnlySpan<int> samples, int start, int end, SignalStorageFormat format)
        {
            var (_, minimum, maximum) = GetFormatInfo(format);
            for (int index = start; index < end; index++)
            {
                int sample = samples[index];
                if (sample != Sample.InvalidSampleAduValue && (sample < minimum || sample > maximum))
                    throw new ArgumentOutOfRangeException(nameof(samples), $"Sample {index} is outside the range for format {(int)format}.");
            }
        }

        private void StartNativeOutput(IReadOnlyList<Signal> signals, int frameWidth)
        {
            int groupCount = (int)signals[^1].Group + 1;
            for (int group = 0; group < groupCount; group++)
            {
                string destination = outputRecordPath + GroupFileSuffix(group);
                if (File.Exists(destination))
                    throw new IOException($"A signal output file already exists at '{destination}'.");
            }

            CreateNativeScratch(GroupFileSuffix(groupCount - 1).Length);
            var files = new OutputFile[groupCount];
            for (int group = 0; group < groupCount; group++)
            {
                string suffix = GroupFileSuffix(group);
                string destination = outputRecordPath + suffix;
                files[group] = new OutputFile(nativeRecordPath + suffix,
                    Path.Combine(scratchDirectory, "record" + suffix), destination + stagedSuffix, destination);
            }
            outputFiles = files;

            var definitions = new NativeSignal[signals.Count];
            var descriptions = new IntPtr[signals.Count];
            var dataNames = new IntPtr[groupCount];
            frame = new int[frameWidth];
            try
            {
                for (int group = 0; group < groupCount; group++)
                    dataNames[group] = Marshal.StringToHGlobalAnsi(outputFiles[group].NativeName);
                for (int channel = 0; channel < signals.Count; channel++)
                {
                    Signal signal = signals[channel];
                    string description = string.IsNullOrWhiteSpace(signal.Description)
                        ? FormattableString.Invariant($"Channel {channel + 1}")
                        : signal.Description;
                    descriptions[channel] = Marshal.StringToHGlobalAnsi(description);
                    definitions[channel] = signal.WithNativeOutputNames(dataNames[(int)signal.Group], descriptions[channel]);
                }
                // osigfopen copies the descriptors and their strings into native-owned storage.
                PInvoke.OpenManagedSignalOutput(this, definitions);
            }
            finally
            {
                foreach (IntPtr dataName in dataNames)
                    Marshal.FreeHGlobal(dataName);
                foreach (IntPtr description in descriptions)
                    Marshal.FreeHGlobal(description);
            }
        }

        private static string GroupFileSuffix(int group)
        {
            return group == 0 ? ".dat" : FormattableString.Invariant($"_{group}.dat");
        }

        private void CreateNativeScratch(int fileSuffixLength)
        {
            string name = $"wfdb_{Guid.NewGuid():N}";
            string targetDirectory = Path.GetDirectoryName(outputRecordPath);
            string systemTemp = Path.GetTempPath();
            if (TryCreateNativeScratch(targetDirectory, name, fileSuffixLength, relative: false) ||
                TryCreateNativeScratch(systemTemp, name, fileSuffixLength, relative: false) ||
                TryCreateNativeScratch(Environment.CurrentDirectory, name, fileSuffixLength, relative: true))
                return;

            throw new IOException("WFDB needs a writable staging path for naming its native output files.");
        }

        private bool TryCreateNativeScratch(string directory, string name, int fileSuffixLength, bool relative)
        {
            string path = Path.Combine(directory, name);
            string nativePath = Path.Combine(relative ? name : path, "record").Replace(Path.DirectorySeparatorChar, '/');
            // WFDB checks record names before opening a header and limits the signal file name plus description.
            if (nativePath.Length + fileSuffixLength + Signal.MaxDescriptionLength > 200)
                return false;
            foreach (char character in nativePath)
            {
                if (!char.IsAsciiLetterOrDigit(character) && character is not ('_' or '-' or '~' or '/') &&
                    !(OperatingSystem.IsWindows() && character == ':'))
                    return false;
            }

            try
            {
                Directory.CreateDirectory(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return false;
            }
            scratchDirectory = path;
            nativeRecordPath = nativePath;
            return true;
        }

        private void EnsureNativeOutputIsOpen()
        {
            if (!ReferenceEquals(this, PInvoke.ManagedSignalOutput))
                throw new InvalidOperationException("The native WFDB output session was closed before the record was saved.");
        }

        internal void Save(double samplingFrequency)
        {
            lock (PInvoke.SignalOutputLock)
                SaveCore(samplingFrequency);
        }

        private void SaveCore(double samplingFrequency)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (frameCount == 0)
                throw new InvalidOperationException("Write at least one frame before saving the record.");

            int filesPublished = 0;
            try
            {
                EnsureNativeOutputIsOpen();
                string nativeHeaderPath = Path.Combine(scratchDirectory, "record.hea");
                if (!string.Equals(Path.GetFullPath(nativeRecordPath + ".hea"), nativeHeaderPath,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    throw new IOException("The working directory changed while WFDB used a relative staging path.");
                if (PInvoke.NewHeaderNative(nativeRecordPath) != 0)
                    throw NativeWriteError("creating the signal header");
                if (PInvoke.CloseManagedSignalOutput(this) != 0)
                    throw NativeWriteError("closing the output files");

                StageHeader(nativeHeaderPath, samplingFrequency);
                foreach (var file in outputFiles)
                    File.Move(file.ScratchPath, file.StagedPath);
                DeleteNativeScratch();

                foreach (var file in outputFiles)
                {
                    File.Move(file.StagedPath, file.Destination);
                    filesPublished++;
                }
                File.Move(stagedHeaderPath, headerPath);
                disposed = true;
            }
            catch
            {
                try
                {
                    for (int i = 0; i < filesPublished; i++)
                        File.Delete(outputFiles[i].Destination);
                }
                finally
                {
                    Dispose();
                }
                throw;
            }
        }

        private void StageHeader(string nativeHeaderPath, double samplingFrequency)
        {
            string[] lines = File.ReadAllLines(nativeHeaderPath, Encoding.ASCII);
            if (lines.Length < 2)
                throw new IOException("WFDB returned an unexpected output header.");

            string[] fields = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 4 || fields[0] != nativeRecordPath ||
                !int.TryParse(fields[1], out int channelCount) || channelCount != lines.Length - 1)
                throw new IOException("WFDB returned an unexpected record line.");

            // Use the requested output frequency without changing the native input conversion state.
            // Counts, checksums, and signal metadata come from newheader.
            lines[0] = FormattableString.Invariant($"{recordName} {fields[1]} {samplingFrequency:R} {fields[3]}");
            var publishedNames = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var file in outputFiles)
                publishedNames.Add(file.NativeName, Path.GetFileName(file.Destination));
            for (int channel = 1; channel < lines.Length; channel++)
            {
                int end = lines[channel].IndexOf(' ');
                if (end < 0 || !publishedNames.TryGetValue(lines[channel][..end], out string publishedName))
                    throw new IOException("WFDB returned an unexpected signal file name.");
                lines[channel] = publishedName + lines[channel][end..];
            }

            using var header = new StreamWriter(new FileStream(stagedHeaderPath, FileMode.CreateNew, FileAccess.Write), Encoding.ASCII);
            header.NewLine = "\r\n";
            foreach (string line in lines)
                header.WriteLine(line);
        }

        private static IOException NativeWriteError(string operation)
        {
            return new IOException($"WFDB failed while {operation}. {Wfdb.LastErrorMessage}");
        }

        private void DeleteNativeScratch()
        {
            if (scratchDirectory == null)
                return;
            File.Delete(Path.Combine(scratchDirectory, "record.hea"));
            foreach (var file in outputFiles)
                File.Delete(file.ScratchPath);
            Directory.Delete(scratchDirectory);
            scratchDirectory = null;
        }

        /// <summary>Releases the writer and removes any staged files.</summary>
        public void Dispose()
        {
            lock (PInvoke.SignalOutputLock)
                DisposeCore();
        }

        private void DisposeCore()
        {
            if (disposed)
                return;
            disposed = true;
            if (scratchDirectory == null && frame == null)
                return;
            try
            {
                PInvoke.CloseManagedSignalOutput(this);
                DeleteNativeScratch();
            }
            finally
            {
                try
                {
                    File.Delete(stagedHeaderPath);
                }
                finally
                {
                    foreach (var file in outputFiles)
                        File.Delete(file.StagedPath);
                }
            }
        }
    }
}
