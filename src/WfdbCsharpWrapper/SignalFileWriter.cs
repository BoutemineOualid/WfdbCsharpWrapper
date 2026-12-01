using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WfdbCsharpWrapper
{
    /// <summary>
    /// Stages signal samples and publishes a single-segment WFDB record.
    /// </summary>
    internal sealed class SignalFileWriter : IDisposable
    {
        private const int Format212MissingSample = -2048;
        private const int Format212MaxSample = 2047;

        private readonly string recordName;
        private readonly string dataPath;
        private readonly string headerPath;
        private readonly string stagedDataPath;
        private readonly string stagedHeaderPath;
        private FileStream data;
        private byte[] frameBytes;
        private short[] initialValues;
        private short[] checksums;
        private int? pending212Sample;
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

        internal void WriteFrame(ReadOnlySpan<int> samples, IReadOnlyList<Signal> signals)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            int channelCount = signals.Count;
            if (channelCount == 0)
                throw new InvalidOperationException("Add at least one signal before writing a frame.");
            if (samples.Length != channelCount)
                throw new ArgumentException("Supply exactly one sample per channel.", nameof(samples));
            if (frameCount == int.MaxValue)
                throw new InvalidOperationException("The record has reached the maximum supported frame count.");

            var format = signals[0].Format;
            (int minimum, int maximum) = format == SignalStorageFormat.Sf212Bit
                ? (Format212MissingSample, Format212MaxSample)
                : (short.MinValue, short.MaxValue);
            for (int channel = 0; channel < samples.Length; channel++)
            {
                int sample = samples[channel];
                if (sample != Sample.InvalidSampleAduValue && (sample < minimum || sample > maximum))
                    throw new ArgumentOutOfRangeException(nameof(samples), $"Sample for channel {channel} is outside the range for format {(int)format}.");
            }

            try
            {
                if (data == null)
                {
                    // An odd channel count can complete a pair left over from the preceding frame.
                    int byteCapacity = format == SignalStorageFormat.Sf212Bit
                        ? checked((channelCount / 2 + channelCount % 2) * 3)
                        : checked(channelCount * sizeof(short));
                    frameBytes = new byte[byteCapacity];
                    initialValues = new short[channelCount];
                    checksums = new short[channelCount];
                    data = new FileStream(stagedDataPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                }
                int byteCount = format == SignalStorageFormat.Sf212Bit ? Encode212(samples) : Encode16(samples);
                data.Write(frameBytes.AsSpan(0, byteCount));
            }
            catch (IOException)
            {
                Dispose();
                throw;
            }

            for (int channel = 0; channel < samples.Length; channel++)
            {
                short storedSample = (short)(format == SignalStorageFormat.Sf212Bit ? GetFormat212Value(samples[channel]) : samples[channel]);
                if (frameCount == 0)
                    initialValues[channel] = storedSample;
                checksums[channel] = unchecked((short)(checksums[channel] + storedSample));
            }
            frameCount++;
        }

        private int Encode16(ReadOnlySpan<int> samples)
        {
            for (int channel = 0; channel < samples.Length; channel++)
                BinaryPrimitives.WriteInt16LittleEndian(frameBytes.AsSpan(channel * sizeof(short)), (short)samples[channel]);
            return samples.Length * sizeof(short);
        }

        private int Encode212(ReadOnlySpan<int> samples)
        {
            int byteCount = 0;
            foreach (int value in samples)
            {
                int sample = GetFormat212Value(value) & 0xfff;
                if (pending212Sample is not int first)
                {
                    pending212Sample = sample;
                    continue;
                }

                frameBytes[byteCount++] = (byte)(first & 0xff);
                frameBytes[byteCount++] = (byte)((first >> 8) | ((sample >> 8) << 4));
                frameBytes[byteCount++] = (byte)(sample & 0xff);
                pending212Sample = null;
            }
            return byteCount;
        }

        private static int GetFormat212Value(int sample)
        {
            return sample == Sample.InvalidSampleAduValue ? Format212MissingSample : sample;
        }

        internal void Save(IReadOnlyList<Signal> signals, double samplingFrequency)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (frameCount == 0)
                throw new InvalidOperationException("Write at least one frame before saving the record.");

            bool dataPublished = false;
            try
            {
                if (pending212Sample is int last)
                {
                    Span<byte> trailingBytes = stackalloc byte[2];
                    BinaryPrimitives.WriteUInt16LittleEndian(trailingBytes, (ushort)last);
                    data.Write(trailingBytes);
                }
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
                            $"{recordName}.dat {(int)signal.Format} {gain} {signal.AdcResolution} {signal.AdcZero} {initialValues[channel]} {checksums[channel]} 0 {description}"));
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
