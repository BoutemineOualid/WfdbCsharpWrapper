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
        private readonly string dataPath;
        private readonly string headerPath;
        private readonly string stagedDataPath;
        private readonly string stagedHeaderPath;
        private string scratchDirectory;
        private string nativeRecordPath;
        private int[] frame;
        private int frameCount;
        private bool disposed;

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

            dataPath = fullPath + ".dat";
            headerPath = fullPath + ".hea";
            if (!Directory.Exists(Path.GetDirectoryName(fullPath)))
                throw new DirectoryNotFoundException("The output directory must already exist.");
            if (File.Exists(dataPath) || File.Exists(headerPath))
                throw new IOException("A signal or header file already exists for this record.");

            string suffix = $".{Guid.NewGuid():N}.tmp";
            stagedDataPath = dataPath + suffix;
            stagedHeaderPath = headerPath + suffix;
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
                SignalStorageFormat.Sf80Bit => (8, sbyte.MinValue, sbyte.MaxValue),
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

            var format = signals[0].Format;
            var (_, minimum, maximum) = GetFormatInfo(format);
            for (int index = 0; index < samples.Length; index++)
            {
                int sample = samples[index];
                if (sample != Sample.InvalidSampleAduValue && (sample < minimum || sample > maximum))
                    throw new ArgumentOutOfRangeException(nameof(samples), $"Sample {index} is outside the range for format {(int)format}.");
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

        private void StartNativeOutput(IReadOnlyList<Signal> signals, int frameWidth)
        {
            CreateNativeScratch();
            var definitions = new Signal[signals.Count];
            var descriptions = new IntPtr[signals.Count];
            frame = new int[frameWidth];
            IntPtr dataName = Marshal.StringToHGlobalAnsi(nativeRecordPath + ".dat");
            try
            {
                for (int channel = 0; channel < signals.Count; channel++)
                {
                    Signal signal = signals[channel];
                    string description = string.IsNullOrWhiteSpace(signal.Description)
                        ? FormattableString.Invariant($"Channel {channel + 1}")
                        : signal.Description;
                    descriptions[channel] = Marshal.StringToHGlobalAnsi(description);
                    definitions[channel] = signal.WithNativeOutputNames(dataName, descriptions[channel]);
                }
                // osigfopen copies the descriptors and their strings into native-owned storage.
                PInvoke.OpenManagedSignalOutput(this, definitions);
            }
            finally
            {
                Marshal.FreeHGlobal(dataName);
                foreach (IntPtr description in descriptions)
                    Marshal.FreeHGlobal(description);
            }
        }

        private void CreateNativeScratch()
        {
            string name = $"wfdb_{Guid.NewGuid():N}";
            string targetDirectory = Path.GetDirectoryName(dataPath);
            string systemTemp = Path.GetTempPath();
            if (TryCreateNativeScratch(targetDirectory, name, relative: false) ||
                TryCreateNativeScratch(systemTemp, name, relative: false) ||
                TryCreateNativeScratch(Environment.CurrentDirectory, name, relative: true))
                return;

            throw new IOException("WFDB needs a writable staging path for naming its native output files.");
        }

        private bool TryCreateNativeScratch(string directory, string name, bool relative)
        {
            string path = Path.Combine(directory, name);
            string nativePath = Path.Combine(relative ? name : path, "record").Replace(Path.DirectorySeparatorChar, '/');
            // WFDB checks record names before opening a header and limits the signal file name plus description.
            if (nativePath.Length + ".dat".Length + Signal.MaxDescriptionLength > 200)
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

            bool dataPublished = false;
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
                File.Move(Path.Combine(scratchDirectory, "record.dat"), stagedDataPath);
                DeleteNativeScratch();

                File.Move(stagedDataPath, dataPath);
                dataPublished = true;
                File.Move(stagedHeaderPath, headerPath);
                disposed = true;
            }
            catch
            {
                try
                {
                    if (dataPublished)
                        File.Delete(dataPath);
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
            string nativeFilePrefix = nativeRecordPath + ".dat ";
            for (int channel = 1; channel < lines.Length; channel++)
            {
                if (!lines[channel].StartsWith(nativeFilePrefix, StringComparison.Ordinal))
                    throw new IOException("WFDB returned an unexpected signal file name.");
                lines[channel] = Path.GetFileName(dataPath) + " " + lines[channel][nativeFilePrefix.Length..];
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
            File.Delete(Path.Combine(scratchDirectory, "record.dat"));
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
                    File.Delete(stagedDataPath);
                }
            }
        }
    }
}
