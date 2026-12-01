using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace WfdbCsharpWrapper
{
    /// <summary>
    /// Creates a single-segment, format 16 WFDB record with one digital sample per channel per frame.
    /// </summary>
    /// <remarks>Call <see cref="Complete"/> to publish the record. Disposing an incomplete writer discards its output.</remarks>
    public sealed class SignalWriter : IDisposable
    {
        private const int MaxRecordNameLength = 50;

        private readonly string recordName;
        private readonly string dataPath;
        private readonly string headerPath;
        private readonly string stagedDataPath;
        private readonly string stagedHeaderPath;
        private readonly double samplingFrequency;
        private readonly FileStream data;
        private readonly byte[] frameBytes;
        private readonly short[] initialValues;
        private readonly short[] checksums;
        private int frameCount;
        private bool disposed;

        /// <summary>Starts a new record in an existing directory without overwriting files.</summary>
        /// <param name="recordPath">A path including the record name, without an extension.</param>
        /// <param name="samplingFrequency">The shared sampling frequency in Hz.</param>
        /// <param name="channelCount">The number of channels in each frame.</param>
        public SignalWriter(string recordPath, Frequency samplingFrequency, int channelCount)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(recordPath);
            if (!double.IsFinite(samplingFrequency.Value) || samplingFrequency.Value <= 0)
                throw new ArgumentOutOfRangeException(nameof(samplingFrequency), "Specify a finite, positive sampling frequency.");
            if (channelCount < 1 || channelCount > Array.MaxLength / sizeof(short))
                throw new ArgumentOutOfRangeException(nameof(channelCount));

            string fullPath = Path.GetFullPath(recordPath);
            recordName = Path.GetFileName(fullPath);
            if (recordName.Length == 0 || recordName.Length > MaxRecordNameLength)
                throw new ArgumentException("Specify a record name of 1 to 50 characters.", nameof(recordPath));
            foreach (char character in recordName)
                if (!char.IsAsciiLetterOrDigit(character) && character != '_')
                    throw new ArgumentException("Use only ASCII letters, digits, and underscores in the record name.", nameof(recordPath));

            dataPath = fullPath + ".dat";
            headerPath = fullPath + ".hea";
            if (File.Exists(dataPath) || File.Exists(headerPath))
                throw new IOException("A signal or header file already exists for this record.");

            string suffix = $".{Guid.NewGuid():N}.tmp";
            stagedDataPath = dataPath + suffix;
            stagedHeaderPath = headerPath + suffix;
            this.samplingFrequency = samplingFrequency.Value;
            frameBytes = new byte[channelCount * sizeof(short)];
            initialValues = new short[channelCount];
            checksums = new short[channelCount];
            data = new FileStream(stagedDataPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }

        /// <summary>Writes one signed 16-bit digital sample per channel in channel order.</summary>
        /// <remarks>The value -32768 represents a missing sample in WFDB format 16.</remarks>
        public void WriteFrame(ReadOnlySpan<int> samples)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (samples.Length != initialValues.Length)
                throw new ArgumentException("Supply exactly one sample per channel.", nameof(samples));
            if (frameCount == int.MaxValue)
                throw new InvalidOperationException("The record has reached the maximum supported frame count.");

            for (int channel = 0; channel < samples.Length; channel++)
            {
                int sample = samples[channel];
                if (sample is < short.MinValue or > short.MaxValue)
                    throw new ArgumentOutOfRangeException(nameof(samples), $"Sample for channel {channel} is outside the signed 16-bit range.");
                BinaryPrimitives.WriteInt16LittleEndian(frameBytes.AsSpan(channel * sizeof(short)), (short)sample);
            }

            try
            {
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

        /// <summary>Finishes the data file and publishes it with its WFDB header.</summary>
        public void Complete()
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
                        header.WriteLine(FormattableString.Invariant(
                            $"{recordName}.dat 16 0 16 0 {initialValues[channel]} {checksums[channel]} 0 Channel {channel + 1}"));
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
