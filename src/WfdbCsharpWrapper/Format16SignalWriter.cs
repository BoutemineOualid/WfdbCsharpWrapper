using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WfdbCsharpWrapper
{
    /// <summary>
    /// Creates a single-segment, format 16 WFDB record with one digital sample per channel per frame.
    /// </summary>
    internal sealed class Format16SignalWriter : IDisposable
    {
        private readonly string recordName;
        private readonly string dataPath;
        private readonly string headerPath;
        private readonly string stagedDataPath;
        private readonly string stagedHeaderPath;
        private FileStream data;
        private byte[] frameBytes;
        private short[] initialValues;
        private short[] checksums;
        private int frameCount;
        private bool disposed;

        internal Format16SignalWriter(string recordPath)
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

        internal void WriteFrame(ReadOnlySpan<int> samples, int channelCount)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (channelCount == 0)
                throw new InvalidOperationException("Add at least one signal before writing a frame.");
            if (samples.Length != channelCount)
                throw new ArgumentException("Supply exactly one sample per channel.", nameof(samples));
            if (frameCount == int.MaxValue)
                throw new InvalidOperationException("The record has reached the maximum supported frame count.");

            for (int channel = 0; channel < samples.Length; channel++)
            {
                int sample = samples[channel];
                if (sample is < short.MinValue or > short.MaxValue)
                    throw new ArgumentOutOfRangeException(nameof(samples), $"Sample for channel {channel} is outside the signed 16-bit range.");
            }

            try
            {
                if (data == null)
                {
                    frameBytes = new byte[checked(channelCount * sizeof(short))];
                    initialValues = new short[channelCount];
                    checksums = new short[channelCount];
                    data = new FileStream(stagedDataPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                }
                for (int channel = 0; channel < samples.Length; channel++)
                    BinaryPrimitives.WriteInt16LittleEndian(frameBytes.AsSpan(channel * sizeof(short)), (short)samples[channel]);
                data.Write(frameBytes);
            }
            catch (IOException)
            {
                Dispose();
                throw;
            }

            for (int channel = 0; channel < samples.Length; channel++)
            {
                if (frameCount == 0)
                    initialValues[channel] = (short)samples[channel];
                checksums[channel] = unchecked((short)(checksums[channel] + samples[channel]));
            }
            frameCount++;
        }

        internal void Complete(IReadOnlyList<Signal> signals, double samplingFrequency)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (frameCount == 0)
                throw new InvalidOperationException("Write at least one frame before completing the record.");

            bool dataPublished = false;
            try
            {
                data.Dispose();
                using (var header = new StreamWriter(new FileStream(stagedHeaderPath, FileMode.CreateNew, FileAccess.Write), Encoding.ASCII))
                {
                    header.NewLine = "\r\n";
                    header.WriteLine(FormattableString.Invariant($"{recordName} {initialValues.Length} {samplingFrequency:R} {frameCount}"));
                    for (int channel = 0; channel < initialValues.Length; channel++)
                    {
                        var signal = signals[channel];
                        string gain = FormattableString.Invariant($"{signal.Gain.Value:R}");
                        if (signal.Baseline != signal.AdcZero)
                            gain += FormattableString.Invariant($"({signal.Baseline})");
                        if (!string.IsNullOrEmpty(signal.Units))
                            gain += "/" + signal.Units;
                        string description = string.IsNullOrWhiteSpace(signal.Description)
                            ? FormattableString.Invariant($"Channel {channel + 1}")
                            : signal.Description;
                        header.WriteLine(FormattableString.Invariant(
                            $"{recordName}.dat 16 {gain} {signal.AdcResolution} {signal.AdcZero} {initialValues[channel]} {checksums[channel]} 0 {description}"));
                    }
                }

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

        /// <summary>Releases the writer and removes any staged files.</summary>
        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            if (data == null)
                return;
            try
            {
                data.Dispose();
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
