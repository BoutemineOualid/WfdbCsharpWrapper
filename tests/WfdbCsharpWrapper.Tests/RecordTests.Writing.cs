using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace WfdbCsharpWrapper.Test
{
    partial class RecordTests
    {
        private string directory;

        private string CreateOutputPath()
        {
            directory = $"wfdb-signal-{Guid.NewGuid():N}";
            Directory.CreateDirectory(directory);
            return Path.Combine(directory, "trial");
        }

        [TearDown]
        public void DeleteOutputDirectory()
        {
            if (directory == null)
                return;
            Directory.Delete(directory, recursive: true);
            directory = null;
        }

        [Test]
        public void SaveWritesExpectedFilesThatTheNativeReaderCanOpen()
        {
            string recordPath = CreateOutputPath();
            using var writer = Record.Create(recordPath, 125.5);
            writer.AddSignal();
            writer.AddSignal();
            writer.WriteFrame([32767, -300]);
            writer.WriteFrame([291, -32768]);
            Assert.That(File.Exists(recordPath + ".dat"), Is.False);
            Assert.That(File.Exists(recordPath + ".hea"), Is.False);
            writer.Save();

            Assert.That(File.ReadAllBytes(recordPath + ".dat"), Is.EqualTo(new byte[]
            {
                0xff, 0x7f, 0xd4, 0xfe, 0x23, 0x01, 0x00, 0x80
            }));
            Assert.That(File.ReadAllLines(recordPath + ".hea"), Is.EqualTo(new[]
            {
                "trial 2 125.5 2",
                "trial.dat 16 0 16 0 32767 -32478 0 Channel 1",
                "trial.dat 16 0 16 0 -300 32468 0 Channel 2"
            }));

            using var input = new Record(recordPath);
            input.Open();
            Assert.That(input.SamplingFrequency.Value, Is.EqualTo(125.5));
            Assert.That(input[0].NumberOfSamples, Is.EqualTo(2));
            Assert.That(input[1].Format, Is.EqualTo(SignalStorageFormat.Sf16Bit));
            var frames = input.GetSamples(3).Select(frame => frame.Select(sample => sample.Adu).ToArray()).ToArray();
            Assert.That(frames, Is.EqualTo(new[] { new[] { 32767, -300 }, new[] { 291, -32768 } }));
        }

        [Test]
        public void InvalidFramesLeaveTheWriterUsable()
        {
            string recordPath = CreateOutputPath();
            using var writer = Record.Create(recordPath, 100);
            Assert.Throws<InvalidOperationException>(() => writer.WriteFrame([]));
            writer.AddSignal();
            writer.AddSignal();
            Assert.Throws<InvalidOperationException>(() => writer.Save());
            Assert.Throws<ArgumentException>(() => writer.WriteFrame([1]));
            Assert.Throws<ArgumentOutOfRangeException>(() => writer.WriteFrame([1, 32768]));
            Assert.Throws<ArgumentOutOfRangeException>(() => writer.WriteFrame([-32769, 1]));
            writer.WriteFrame([1, 2]);
            writer.Save();

            Assert.That(File.ReadAllBytes(recordPath + ".dat"), Is.EqualTo(new byte[] { 1, 0, 2, 0 }));
            Assert.Throws<ObjectDisposedException>(() => writer.WriteFrame([3, 4]));
        }

        [Test]
        public void DisposalDiscardsAnIncompleteRecord()
        {
            using (var writer = Record.Create(CreateOutputPath(), 100))
            {
                writer.AddSignal();
                writer.WriteFrame([42]);
            }

            Assert.That(Directory.GetFileSystemEntries(directory), Is.Empty);
        }

        [Test]
        public void SavePreservesAnExistingHeaderAndCleansUpItsOwnData()
        {
            string recordPath = CreateOutputPath();
            using var writer = Record.Create(recordPath, 100);
            writer.AddSignal();
            writer.WriteFrame([42]);
            string header = recordPath + ".hea";
            File.WriteAllText(header, "Existing header");

            Assert.Throws<IOException>(() => writer.Save());
            Assert.That(File.ReadAllText(header), Is.EqualTo("Existing header"));
            Assert.That(Directory.GetFiles(directory).Select(Path.GetFileName), Is.EqualTo(new[] { "trial.hea" }));
            Assert.Throws<IOException>(() => Record.Create(recordPath, 100));
        }

        [Test]
        public void SignalWritingPreservesTheCurrentNativeReadSession()
        {
            string recordPath = CreateOutputPath();
            using var input = new Record("data/100s");
            input.Open();
            var signal = input[0];
            var sourceFrames = input.GetSamples(3);
            input.Seek(0);

            using (var writer = input.CreateOutput(recordPath, SignalStorageFormat.Sf16Bit))
            {
                writer.SamplingFrequency = 125;
                Assert.That(writer[0].Description, Is.EqualTo(signal.Description));
                Assert.That(writer[0].Format, Is.EqualTo(SignalStorageFormat.Sf16Bit));
                Assert.That(writer[0].Gain.Value, Is.EqualTo(signal.Gain.Value));
                Assert.Throws<InvalidOperationException>(() => writer[0].ReadNext());
                Assert.Throws<InvalidOperationException>(() => writer.GetSamples(1));
                writer.WriteFrame([291, -300]);
                Assert.That(input.GetSamples(1).Single(), Is.EqualTo(sourceFrames[0]));
                writer.Save();
                Assert.That(input.GetSamples(1).Single(), Is.EqualTo(sourceFrames[1]));
            }

            Assert.That(input.GetSamples(1).Single(), Is.EqualTo(sourceFrames[2]));
            Assert.That((int)Time.Parse("1"), Is.EqualTo(360));
            var header = File.ReadAllLines(recordPath + ".hea");
            Assert.That(header[0], Is.EqualTo("trial 2 125 1"));
            Assert.That(header[1], Is.EqualTo("trial.dat 16 200 11 1024 291 291 0 MLII"));
        }

        [Test]
        public void InvalidRecordSettingsLeaveNoFiles()
        {
            string recordPath = CreateOutputPath();
            Assert.Throws<ArgumentOutOfRangeException>(() => Record.Create(recordPath, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Record.Create(recordPath, double.NaN));
            Assert.Throws<ArgumentException>(() => Record.Create(recordPath + ".hea", 100));
            Assert.That(Directory.GetFileSystemEntries(directory), Is.Empty);
        }

        [Test]
        public void FirstFrameFreezesTheOutputLayout()
        {
            using var output = Record.Create(CreateOutputPath(), 100);
            output.AddSignal();
            output.AddSignal(new Signal
            {
                Format = SignalStorageFormat.Sf16Bit,
                AdcResolution = 12
            });
            Assert.That(output.Signals.Count(), Is.EqualTo(2));
            output.RemoveSignal(0);
            Assert.That(output.Signals.Single().AdcResolution, Is.EqualTo(12));
            output.SamplingFrequency = 200;

            output.WriteFrame([42]);
            Assert.Throws<InvalidOperationException>(() => output.AddSignal());
            Assert.Throws<InvalidOperationException>(() => output.RemoveSignal(0));
            Assert.Throws<InvalidOperationException>(() => output.SamplingFrequency = 250);
            output.Save();
        }

        [Test]
        public void CopyUsesSourceFormatsUnlessExplicitlyOverridden()
        {
            string recordPath = CreateOutputPath();
            using (var source = new Record("data/100s"))
            {
                source.Open();
                var error = Assert.Throws<NotSupportedException>(() => source.CreateOutput(recordPath, SignalStorageFormat.NullSignal));
                Assert.That(error.Message, Does.Contain("format 0"));
                Assert.That(Directory.GetFileSystemEntries(directory), Is.Empty);

                using var copy = source.CreateOutput(recordPath, SignalStorageFormat.Sf8Bit);
                copy.WriteFrame([995, 1011]);
                copy.Save();
            }

            string copyPath = Path.Combine(directory, "copy");
            Record preservedCopy;
            using (var format8Source = new Record(recordPath))
            {
                format8Source.Open();
                preservedCopy = format8Source.CreateOutput(copyPath);
            }

            using (preservedCopy)
            {
                Assert.That(preservedCopy.Signals.Select(signal => signal.Format),
                    Is.EqualTo(new[] { SignalStorageFormat.Sf8Bit, SignalStorageFormat.Sf8Bit }));
                preservedCopy.WriteFrame([995, 1011]);
                preservedCopy.Save();
            }
            Assert.That(File.ReadAllLines(copyPath + ".hea")[1], Is.EqualTo("copy.dat 8 200 11 1024 995 995 0 MLII"));
        }

        [Test]
        public void Format212PacksSamplesAcrossFramesAndSavesTheOddTail()
        {
            string recordPath = CreateOutputPath();
            using (var output = Record.Create(recordPath, 125))
            {
                output.AddSignal(SignalStorageFormat.Sf212Bit);
                output.WriteFrame([291]);
                Assert.Throws<ArgumentOutOfRangeException>(() => output.WriteFrame([2048]));
                Assert.Throws<ArgumentOutOfRangeException>(() => output.WriteFrame([-2049]));
                output.WriteFrame([Sample.InvalidSampleAduValue]);
                output.WriteFrame([-1]);
                output.WriteFrame([2047]);
                output.WriteFrame([-2048]);
                output.Save();
                Assert.Throws<ObjectDisposedException>(() => output.WriteFrame([1]));
            }

            Assert.That(File.ReadAllBytes(recordPath + ".dat"), Is.EqualTo(new byte[]
            {
                0x23, 0x81, 0x00, 0xff, 0x7f, 0xff, 0x00, 0x08
            }));
            Assert.That(File.ReadAllLines(recordPath + ".hea")[1], Is.EqualTo("trial.dat 212 0 12 0 291 -1759 0 Channel 1"));

            using var input = new Record(recordPath);
            input.Open();
            Assert.That(input[0].NumberOfSamples, Is.EqualTo(5));
            Assert.That(input[0].Format, Is.EqualTo(SignalStorageFormat.Sf212Bit));
            Assert.That(input.GetSamples(6).Select(frame => frame[0].Adu),
                Is.EqualTo(new[] { 291, Sample.InvalidSampleAduValue, -1, 2047, Sample.InvalidSampleAduValue }));
        }

        [Test]
        public void Format212UsesNativeInitialValueForAMissingFirstSample()
        {
            string recordPath = CreateOutputPath();
            using (var output = Record.Create(recordPath, 100))
            {
                output.AddSignal(SignalStorageFormat.Sf212Bit);
                output.WriteFrame([Sample.InvalidSampleAduValue]);
                output.Save();
            }

            Assert.That(File.ReadAllBytes(recordPath + ".dat"), Is.EqualTo(new byte[] { 0x00, 0x08 }));
            Assert.That(File.ReadAllLines(recordPath + ".hea")[1], Is.EqualTo("trial.dat 212 0 12 0 -32768 -2048 0 Channel 1"));
        }

        [Test]
        public void NativeSignalOutputRejectsASecondWriterUntilTheFirstCloses()
        {
            using var first = Record.Create(CreateOutputPath(), 125);
            using var second = Record.Create(Path.Combine(directory, "second"), 250);
            first.AddSignal();
            second.AddSignal();
            first.WriteFrame([321]);

            Assert.Throws<InvalidOperationException>(() => second.WriteFrame([123]));
            Assert.Throws<InvalidOperationException>(() => PInvoke.putvec([123]));
            Assert.Throws<InvalidOperationException>(() => PInvoke.osigfopen(null, 0));
            first.Save();
            second.WriteFrame([456]);
            second.Save();

            Assert.That(File.ReadAllBytes(first.Name + ".dat"), Is.EqualTo(new byte[] { 0x41, 0x01 }));
            Assert.That(File.ReadAllBytes(second.Name + ".dat"), Is.EqualTo(new byte[] { 0xc8, 0x01 }));
        }

        [Test]
        public void QuitInvalidatesTheOutputWithoutClosingItsReplacement()
        {
            using var interrupted = Record.Create(CreateOutputPath(), 125);
            interrupted.AddSignal();
            interrupted.WriteFrame([321]);
            Wfdb.Quit();

            using var replacement = Record.Create(Path.Combine(directory, "replacement"), 125);
            replacement.AddSignal();
            replacement.WriteFrame([456]);
            Assert.Throws<InvalidOperationException>(() => interrupted.Save());
            replacement.Save();

            Assert.That(File.Exists(interrupted.Name + ".dat"), Is.False);
            Assert.That(File.Exists(interrupted.Name + ".hea"), Is.False);
            Assert.That(File.ReadAllBytes(replacement.Name + ".dat"), Is.EqualTo(new byte[] { 0xc8, 0x01 }));
        }

        [Test]
        public void SavePublishesPortableFilesInADirectoryWithSpaces()
        {
            CreateOutputPath();
            string destination = Path.Combine(directory, "with spaces");
            Directory.CreateDirectory(destination);
            string recordPath = Path.Combine(destination, "trial");

            using var output = Record.Create(recordPath, 125.125);
            output.AddSignal();
            output.WriteFrame([-3]);
            output.Save();

            Assert.That(File.ReadAllLines(recordPath + ".hea"), Is.EqualTo(new[]
            {
                "trial 1 125.125 1",
                "trial.dat 16 0 16 0 -3 -3 0 Channel 1"
            }));
            Assert.That(File.ReadAllBytes(recordPath + ".dat"), Is.EqualTo(new byte[] { 0xfd, 0xff }));
            Assert.That(Directory.GetFiles(destination).Length, Is.EqualTo(2));
        }

        [Test]
        public void CopyPreservesFormat212FromTheNativeFixture()
        {
            string recordPath = CreateOutputPath();
            const int framesToCopy = 5;
            int[][] expectedFrames;
            using (var source = new Record("data/100s"))
            {
                source.Open();
                using var output = source.CreateOutput(recordPath);
                expectedFrames = source.GetSamples(framesToCopy)
                    .Select(frame => frame.Select(sample => sample.Adu).ToArray()).ToArray();
                foreach (var frame in expectedFrames)
                    output.WriteFrame(frame);
                output.Save();
            }

            var originalBytes = new byte[framesToCopy * 3];
            using (var original = File.OpenRead("data/100s.dat"))
                original.ReadExactly(originalBytes);
            Assert.That(File.ReadAllBytes(recordPath + ".dat"), Is.EqualTo(originalBytes));

            using var copy = new Record(recordPath);
            copy.Open();
            Assert.That(copy.Signals.Select(signal => signal.Format),
                Is.EqualTo(new[] { SignalStorageFormat.Sf212Bit, SignalStorageFormat.Sf212Bit }));
            Assert.That(copy.GetSamples(framesToCopy + 1).Select(frame => frame.Select(sample => sample.Adu).ToArray()),
                Is.EqualTo(expectedFrames));
        }

        [Test]
        public void OutputRejectsMixedFormatsInOneSignalFile()
        {
            using var output = Record.Create(CreateOutputPath(), 100);
            output.AddSignal(SignalStorageFormat.Sf212Bit);
            Assert.Throws<NotSupportedException>(() => output.AddSignal(SignalStorageFormat.Sf16Bit));
            Assert.That(output.Signals.Single().Format, Is.EqualTo(SignalStorageFormat.Sf212Bit));
            output.WriteFrame([42]);
            output.Save();
        }

        [TestCase(SignalStorageFormat.Sf16Bit, 16, -32767, 32767, "0180FF7F0080")]
        [TestCase(SignalStorageFormat.Sf24Bit, 24, -8388607, 8388607, "010080FFFF7F000080")]
        [TestCase(SignalStorageFormat.Sf32Bit, 32, int.MinValue + 1, int.MaxValue, "01000080FFFFFF7F00000080")]
        [TestCase(SignalStorageFormat.Sf61Bit, 16, -32767, 32767, "80017FFF8000")]
        [TestCase(SignalStorageFormat.Sf80Bit, 8, -127, 127, "01FF00")]
        [TestCase(SignalStorageFormat.Sf160Bit, 16, -32767, 32767, "0100FFFF0000")]
        [TestCase(SignalStorageFormat.Sf212Bit, 12, -2047, 2047, "0178FF0008")]
        [TestCase(SignalStorageFormat.Sf310Bit, 10, -511, 511, "0204FE83")]
        [TestCase(SignalStorageFormat.Sf311Bit, 10, -511, 511, "01FE0720")]
        public void ManagedOutputMatchesNativeFramesAndKnownBytes(
            SignalStorageFormat format, int resolution, int minimum, int maximum, string expectedHex)
        {
            string path = CreateOutputPath();
            int[] samples = [minimum, maximum, Sample.InvalidSampleAduValue];
            using (var output = Record.Create(path, 200))
            {
                output.AddSignal(format);
                if (format != SignalStorageFormat.Sf32Bit)
                {
                    Assert.Throws<ArgumentOutOfRangeException>(() => output.WriteFrame([minimum - 2]));
                    Assert.Throws<ArgumentOutOfRangeException>(() => output.WriteFrame([maximum + 1]));
                }
                foreach (int sample in samples)
                    output.WriteFrame([sample]);
                output.Save();
            }

            Assert.That(File.ReadAllBytes(path + ".dat"), Is.EqualTo(Convert.FromHexString(expectedHex)));
            try
            {
                var signals = new Signal[1];
                Assert.That(PInvoke.isigopen(path, signals, signals.Length), Is.EqualTo(1));
                Assert.That(signals[0].Format, Is.EqualTo(format));
                Assert.That(signals[0].AdcResolution, Is.EqualTo(resolution));
                Assert.That(signals[0].NumberOfSamples, Is.EqualTo(samples.Length));
                Assert.That(PInvoke.sampfreq(null), Is.EqualTo(200));
                var frame = new int[1];
                foreach (int sample in samples)
                {
                    Assert.That(PInvoke.getframe(frame), Is.EqualTo(1));
                    Assert.That(frame[0], Is.EqualTo(sample));
                }
                Assert.That(PInvoke.getframe(frame), Is.EqualTo(-1));
            }
            finally
            {
                Wfdb.Quit();
            }
        }

        [Test]
        public void Format8WritesNativeDifferencesAndRejectsInvalidFramesBeforeAdvancing()
        {
            string path = CreateOutputPath();
            int[][] expected = [[1000, 1127, -10000, 42], [999, 1126, -9873, 43], [998, 1125, -10001, 44]];
            using (var output = Record.Create(path, 125))
            {
                output.AddSignal(new Signal { Format = SignalStorageFormat.Sf8Bit, SamplesPerFrame = 2 });
                output.AddSignal(SignalStorageFormat.Sf8Bit);
                output.AddSignal(SignalStorageFormat.Sf16Bit, group: 1);

                Assert.Throws<ArgumentOutOfRangeException>(() => output.WriteFrame([1000, 1128, -10000, 42]));
                Assert.Throws<ArgumentOutOfRangeException>(() => output.WriteFrame([1000, 1127, Sample.InvalidSampleAduValue, 42]));
                output.WriteFrame(expected[0]);

                Assert.Throws<ArgumentOutOfRangeException>(() => output.WriteFrame([998, 1125, -10000, 43]));
                Assert.Throws<ArgumentOutOfRangeException>(() => output.WriteFrame([999, 1126, -9872, 43]));
                Assert.Throws<ArgumentOutOfRangeException>(() => output.WriteFrame([999, 1126, -9873, 32768]));
                output.WriteFrame(expected[1]);
                output.WriteFrame(expected[2]);
                output.Save();
            }

            Assert.That(File.ReadAllBytes(path + ".dat"), Is.EqualTo(Convert.FromHexString("007F00807F7F807F80")));
            Assert.That(File.ReadAllBytes(path + "_1.dat"), Is.EqualTo(Convert.FromHexString("2A002B002C00")));
            try
            {
                var signals = new Signal[3];
                Assert.That(PInvoke.isigopen(path, signals, signals.Length), Is.EqualTo(3));
                Assert.That(signals[0].InitValue.Adu, Is.EqualTo(1000));
                Assert.That(signals[1].InitValue.Adu, Is.EqualTo(-10000));
                Assert.That(signals[0].NumberOfSamples, Is.EqualTo(expected.Length));
                var frame = new int[4];
                foreach (var values in expected)
                {
                    Assert.That(PInvoke.getframe(frame), Is.EqualTo(3));
                    Assert.That(frame, Is.EqualTo(values));
                }
                Assert.That(PInvoke.getframe(frame), Is.EqualTo(-1));
            }
            finally
            {
                Wfdb.Quit();
            }
        }

        [Test]
        public void CreateAndCopySeparateGroupsWithDifferentFormats()
        {
            string path = CreateOutputPath();
            string copyPath = Path.Combine(directory, "copy");
            int[][] expected = [[291, -2, 42], [-300, 100, -100]];
            using (var output = Record.Create(path, 125))
            {
                output.AddSignal(new Signal { Format = SignalStorageFormat.Sf16Bit, SamplesPerFrame = 2 });
                output.AddSignal(SignalStorageFormat.Sf80Bit, 1);
                Assert.Throws<ArgumentOutOfRangeException>(() => output.WriteFrame([291, -2, 128]));
                foreach (var frame in expected)
                    output.WriteFrame(frame);
                output.Save();
            }

            using (var input = new Record(path))
            {
                input.Open();
                using var copy = input.CreateOutput(copyPath);
                Assert.That(copy.Signals.Select(signal => (int)signal.Group), Is.EqualTo(new[] { 0, 1 }));
                foreach (var frame in input.GetFrames(3))
                    copy.WriteFrame(frame);
                copy.Save();
            }

            foreach (string destination in new[] { path, copyPath })
            {
                string name = Path.GetFileName(destination);
                var header = File.ReadAllLines(destination + ".hea");
                Assert.That(header[1], Does.StartWith(name + ".dat 16x2 "));
                Assert.That(header[2], Does.StartWith(name + "_1.dat 80 "));
                Assert.That(File.ReadAllBytes(destination + ".dat"), Is.EqualTo(Convert.FromHexString("2301FEFFD4FE6400")));
                Assert.That(File.ReadAllBytes(destination + "_1.dat"), Is.EqualTo(Convert.FromHexString("AA1C")));

                try
                {
                    var channels = new Signal[2];
                    Assert.That(PInvoke.isigopen(destination, channels, 2), Is.EqualTo(2));
                    Assert.That(channels.Select(signal => (int)signal.Group), Is.EqualTo(new[] { 0, 1 }));
                    var frame = new int[3];
                    foreach (var values in expected)
                    {
                        Assert.That(PInvoke.getframe(frame), Is.EqualTo(2));
                        Assert.That(frame, Is.EqualTo(values));
                    }
                    Assert.That(PInvoke.getframe(frame), Is.EqualTo(-1));
                }
                finally
                {
                    Wfdb.Quit();
                }
            }
        }

        [Test]
        public void RemovingTheLastChannelInAGroupRenumbersTheFollowingGroups()
        {
            using var output = Record.Create(CreateOutputPath(), 100);
            Assert.Throws<ArgumentException>(() => output.AddSignal(SignalStorageFormat.Sf16Bit, 1));
            output.AddSignal();
            output.AddSignal(SignalStorageFormat.Sf80Bit, 1);
            output.AddSignal(SignalStorageFormat.Sf61Bit, 2);
            Assert.Throws<ArgumentException>(() => output.AddSignal(SignalStorageFormat.Sf16Bit, 0));
            output.RemoveSignal(1);
            output.AddSignal(SignalStorageFormat.Sf61Bit);
            Assert.That(output.Signals.Select(signal => (int)signal.Group), Is.EqualTo(new[] { 0, 1, 1 }));
            output.WriteFrame([100, 200, 300]);
            output.Save();
        }

        [Test]
        public void SaveRollsBackEarlierGroupsIfAnotherDestinationAlreadyExists()
        {
            string path = CreateOutputPath();
            using var output = Record.Create(path, 100);
            output.AddSignal();
            output.AddSignal(SignalStorageFormat.Sf80Bit, 1);
            output.WriteFrame([42, 7]);

            string existing = path + "_1.dat";
            File.WriteAllText(existing, "Existing output");
            Assert.Throws<IOException>(() => output.Save());

            Assert.That(File.ReadAllText(existing), Is.EqualTo("Existing output"));
            Assert.That(Directory.GetFileSystemEntries(directory), Is.EqualTo(new[] { existing }));
        }

        [TestCase(SignalStorageFormat.Sf310Bit, 4, "0204FE830E00")]
        [TestCase(SignalStorageFormat.Sf310Bit, 5, "0204FE830E00FC07")]
        [TestCase(SignalStorageFormat.Sf311Bit, 4, "01FE07200700")]
        [TestCase(SignalStorageFormat.Sf311Bit, 5, "01FE072007F80F00")]
        public void PackedOutputKeepsTheDeclaredFrameCountWithPartialBlocks(
            SignalStorageFormat format, int frameCount, string expectedHex)
        {
            string path = CreateOutputPath();
            int[] expected = [-511, 511, Sample.InvalidSampleAduValue, 7, -2];
            using (var output = Record.Create(path, 125))
            {
                output.AddSignal(format);
                foreach (int value in expected.Take(frameCount))
                    output.WriteFrame([value]);
                output.Save();
            }
            Assert.That(File.ReadAllBytes(path + ".dat"), Is.EqualTo(Convert.FromHexString(expectedHex)));

            try
            {
                var channels = new Signal[1];
                Assert.That(PInvoke.isigopen(path, channels, 1), Is.EqualTo(1));
                Assert.That(channels[0].NumberOfSamples, Is.EqualTo(frameCount));
                var frame = new int[1];
                foreach (int value in expected.Take(frameCount))
                {
                    Assert.That(PInvoke.getframe(frame), Is.EqualTo(1));
                    Assert.That(frame[0], Is.EqualTo(value));
                }
                if (frameCount == 5)
                {
                    Assert.That(PInvoke.getframe(frame), Is.EqualTo(1));
                    Assert.That(frame[0], Is.Zero);
                }
            }
            finally
            {
                Wfdb.Quit();
            }

            using var input = new Record(path);
            input.Open();
            Assert.That(input.GetFrames(1).Single(), Is.EqualTo(new[] { expected[0] }));
            Assert.That(input.GetFrames(10).Select(frame => frame[0]), Is.EqualTo(expected.Skip(1).Take(frameCount - 1)));
            input.Seek(0);
            Assert.That(input.GetSamples(10).Select(frame => frame[0].Adu), Is.EqualTo(expected.Take(frameCount)));
        }

        [TestCase(SignalStorageFormat.Sf310Bit)]
        [TestCase(SignalStorageFormat.Sf311Bit)]
        public void PackedHighResolutionVectorsStopAfterTheLastDeclaredSample(SignalStorageFormat format)
        {
            string path = CreateOutputPath();
            int[] packed = [1, 2, 3, Sample.InvalidSampleAduValue, 5];
            int[] expected = packed.SelectMany(sample => new[] { sample, sample }).ToArray();
            using (var output = Record.Create(path, 125))
            {
                output.AddSignal(format);
                output.AddSignal(new Signal { Format = SignalStorageFormat.Sf16Bit, SamplesPerFrame = 2, Group = 1 });
                foreach (int sample in packed)
                    output.WriteFrame([sample, 10, 20]);
                output.Save();
            }
            // A trailing frame in the second group lets native WFDB return the packed group's padding.
            using (var stream = File.Open(path + "_1.dat", FileMode.Append))
                stream.Write([10, 0, 20, 0]);

            Wfdb.SetGVMode(GVMode.HighRes);
            try
            {
                using var input = new Record(path);
                input.Open();
                Assert.That(input.GetSamples(3).Select(vector => vector[0].Adu), Is.EqualTo(expected.Take(3)));
                Assert.That(PInvoke.getvec(new Sample[2]), Is.EqualTo(2));
                Assert.That(input.GetSamples(20).Select(vector => vector[0].Adu), Is.EqualTo(expected.Skip(4)));
                Assert.That(input.GetSamples(1), Is.Empty);

                input.Seek(7);
                Assert.That(input.GetSamples(2).Select(vector => vector[0].Adu), Is.EqualTo(expected.Skip(7).Take(2)));
                Assert.That(input.GetSamples(20).Single()[0].Adu, Is.EqualTo(expected[^1]));
                Assert.That(input.GetSamples(1), Is.Empty);

                input.Seek(1);
                Assert.That(input.GetFrames(1).Single()[0], Is.EqualTo(packed[1]));
                Assert.That(input.GetSamples(20).Select(vector => vector[0].Adu),
                    Is.EqualTo(expected.Skip(1).Take(1).Concat(expected.Skip(4))));
                Assert.That(input.GetSamples(1), Is.Empty);
            }
            finally
            {
                Wfdb.SetGVMode(GVMode.LowRes);
            }
        }

        [TestCase(SignalStorageFormat.Sf310Bit, 250, 9)]
        [TestCase(SignalStorageFormat.Sf311Bit, 250, 9)]
        [TestCase(SignalStorageFormat.Sf310Bit, 62.5, 3)]
        [TestCase(SignalStorageFormat.Sf311Bit, 62.5, 3)]
        public void ResampledPackedVectorsStopBeforeInterpolatingPadding(
            SignalStorageFormat format, double frequency, int expectedCount)
        {
            string path = CreateOutputPath();
            using (var output = Record.Create(path, 125))
            {
                output.AddSignal(format);
                foreach (int sample in new[] { 10, 20, 30, 40, 50 })
                    output.WriteFrame([sample]);
                output.Save();
            }

            using var input = new Record(path);
            input.Open();
            Assert.That(PInvoke.SetInputFrequency(frequency), Is.Zero);
            var native = new Sample[1];
            var expected = new int[expectedCount];
            for (int index = 0; index < expectedCount; index++)
            {
                Assert.That(PInvoke.getvec(native), Is.EqualTo(1));
                expected[index] = native[0].Adu;
            }
            if (frequency > 125)
            {
                Assert.That(PInvoke.getvec(native), Is.EqualTo(1));
                Assert.That(expected[^1], Is.EqualTo(50));
            }

            input.Seek(0);
            Assert.That(input.GetSamples(1).Single()[0].Adu, Is.EqualTo(expected[0]));
            Assert.That(input.GetSamples(20).Select(vector => vector[0].Adu), Is.EqualTo(expected.Skip(1)));
            Assert.That(input.GetSamples(1), Is.Empty);

            input.Seek(expectedCount - 1);
            Assert.That(input.GetSamples(20).Single()[0].Adu, Is.EqualTo(50));
            Assert.That(input.GetSamples(1), Is.Empty);

            input.Seek(0);
            var signal = input[0];
            Assert.That(signal.ReadToEnd().Select(sample => sample.Adu), Is.EqualTo(expected));
            Assert.That(signal.IsEof, Is.True);
        }

        [Test]
        public void WriteAndCopyFramesWithDifferentSamplesPerChannel()
        {
            string path = CreateOutputPath();
            string copyPath = Path.Combine(directory, "copy");
            int[][] expected = [[291, -2, -300], [-10, 250, 2048]];
            using (var output = Record.Create(path, 125))
            {
                output.AddSignal(new Signal { Format = SignalStorageFormat.Sf16Bit, SamplesPerFrame = 2 });
                output.AddSignal();
                Assert.Throws<ArgumentException>(() => output.WriteFrame([1, 2]));
                foreach (var frame in expected)
                    output.WriteFrame(frame);
                output.Save();
            }

            try
            {
                var signals = new Signal[2];
                Assert.That(PInvoke.isigopen(path, signals, 2), Is.EqualTo(2));
                Assert.That(signals.Select(signal => signal.SamplesPerFrame), Is.EqualTo(new[] { 2, 1 }));
                var frame = new int[3];
                foreach (var values in expected)
                {
                    Assert.That(PInvoke.getframe(frame), Is.EqualTo(2));
                    Assert.That(frame, Is.EqualTo(values));
                }
                Assert.That(PInvoke.getframe(frame), Is.EqualTo(-1));
            }
            finally
            {
                Wfdb.Quit();
            }

            Wfdb.SetGVMode(GVMode.HighRes);
            try
            {
                using var input = new Record(path);
                input.Open();
                Assert.That(PInvoke.getspf(), Is.EqualTo(2));
                Assert.That(input.SamplingFrequency.Value, Is.EqualTo(125));
                Assert.Throws<ArgumentOutOfRangeException>(() => input.GetFrames(-1));
                var frames = input.GetFrames(3);
                Assert.That(frames, Is.EqualTo(expected));
                using var copy = input.CreateOutput(copyPath);
                foreach (var frame in frames)
                    copy.WriteFrame(frame);
                copy.Save();
            }
            finally
            {
                Wfdb.SetGVMode(GVMode.LowRes);
            }
            Assert.That(File.ReadAllBytes(copyPath + ".dat"), Is.EqualTo(File.ReadAllBytes(path + ".dat")));
            Assert.That(File.ReadAllLines(copyPath + ".hea")[1], Does.Contain("16x2"));
        }
    }
}
