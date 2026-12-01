using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace WfdbCsharpWrapper.Test
{
    [TestFixture]
    public class SignalWriterTests
    {
        private string directory;
        private string recordPath;

        [SetUp]
        public void CreateOutputDirectory()
        {
            directory = $"wfdb-signal-{Guid.NewGuid():N}";
            Directory.CreateDirectory(directory);
            recordPath = Path.Combine(directory, "trial");
        }

        [TearDown]
        public void DeleteOutputDirectory()
        {
            Wfdb.Quit();
            Directory.Delete(directory, recursive: true);
        }

        [Test]
        public void CompleteWritesExpectedFilesThatTheNativeReaderCanOpen()
        {
            using var writer = new SignalWriter(recordPath, 125.5, 2);
            writer.WriteFrame([32767, -300]);
            writer.WriteFrame([291, -32768]);
            writer.Complete();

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
            using var writer = new SignalWriter(recordPath, 100, 2);
            Assert.Throws<InvalidOperationException>(() => writer.Complete());
            Assert.Throws<ArgumentException>(() => writer.WriteFrame([1]));
            Assert.Throws<ArgumentOutOfRangeException>(() => writer.WriteFrame([1, 32768]));
            Assert.Throws<ArgumentOutOfRangeException>(() => writer.WriteFrame([-32769, 1]));
            writer.WriteFrame([1, 2]);
            writer.Complete();

            Assert.That(File.ReadAllBytes(recordPath + ".dat"), Is.EqualTo(new byte[] { 1, 0, 2, 0 }));
            Assert.Throws<ObjectDisposedException>(() => writer.WriteFrame([3, 4]));
        }

        [Test]
        public void DisposalDiscardsAnIncompleteRecord()
        {
            using (var writer = new SignalWriter(recordPath, 100, 1))
                writer.WriteFrame([42]);

            Assert.That(Directory.GetFileSystemEntries(directory), Is.Empty);
        }

        [Test]
        public void CompletionPreservesAnExistingHeaderAndCleansUpItsOwnData()
        {
            using var writer = new SignalWriter(recordPath, 100, 1);
            writer.WriteFrame([42]);
            string header = recordPath + ".hea";
            File.WriteAllText(header, "Existing header");

            Assert.Throws<IOException>(() => writer.Complete());
            Assert.That(File.ReadAllText(header), Is.EqualTo("Existing header"));
            Assert.That(Directory.GetFiles(directory).Select(Path.GetFileName), Is.EqualTo(new[] { "trial.hea" }));
            Assert.Throws<IOException>(() => new SignalWriter(recordPath, 100, 1));
        }

        [Test]
        public void SignalWritingPreservesTheCurrentNativeReadSession()
        {
            using var input = new Record("data/100s");
            input.Open();
            var signal = input[0];
            int firstSample = signal.InitValue.Adu;

            using var writer = new SignalWriter(recordPath, 100, 1);
            writer.WriteFrame([42]);
            writer.Complete();

            Assert.That(signal.ReadNext().Adu, Is.EqualTo(firstSample));
            Assert.That(input.SamplingFrequency.Value, Is.EqualTo(360));
        }

        [Test]
        public void InvalidRecordSettingsLeaveNoFiles()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SignalWriter(recordPath, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SignalWriter(recordPath, double.NaN, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SignalWriter(recordPath, 100, 0));
            Assert.Throws<ArgumentException>(() => new SignalWriter(recordPath + ".hea", 100, 1));
            Assert.That(Directory.GetFileSystemEntries(directory), Is.Empty);
        }
    }
}
