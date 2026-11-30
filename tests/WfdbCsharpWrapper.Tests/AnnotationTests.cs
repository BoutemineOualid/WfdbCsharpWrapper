using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace WfdbCsharpWrapper.Test
{
    [TestFixture]
    public class AnnotationTests
    {
        [Test]
        public void ReadDecodesKnownWfdbAnnotationBytes()
        {
            string directory = $"wfdb-read-{Guid.NewGuid():N}";
            Directory.CreateDirectory(directory);
            string record = $"{directory}/known";

            try
            {
                // Standard WFDB words are little-endian, with a six-bit code and ten-bit data field.
                // This fixture is encoded directly from the format so it is independent of putann.
                File.WriteAllBytes($"{record}.atr",
                [
                    0x78, 0x04, // Normal, delta 120
                    0x00, 0x58, // Note, delta 0
                    0x07, 0xf4, // SUB 7
                    0x02, 0xf8, // CHN 2
                    0x01, 0xf0, // NUM 1
                    0x03, 0xfc, (byte)'t', (byte)'a', (byte)'g', 0, // AUX "tag" with padding
                    0x19, 0x14, // PVC, delta 25, retaining channel and annotator number
                    0x00, 0x00  // End of file
                ]);

                var reader = new Annotator { Name = "atr", Stat = Stat.Read };
                reader.Open(record);
                try
                {
                    var actual = reader.ReadNext(4).Select(annotation => (
                        (int)annotation.Time, (byte)annotation.Type, (byte)annotation.SubType,
                        annotation.ChannelNumber, annotation.AnnotatorNumber, annotation.Aux)).ToArray();
                    var expected = new (int Time, byte Type, byte SubType, byte Channel, byte Number, string Aux)[]
                    {
                        (120, 1, 0, 0, 0, ""),
                        (120, 22, 7, 2, 1, "tag"),
                        (145, 5, 0, 2, 1, "")
                    };

                    Assert.That(actual, Is.EqualTo(expected));
                }
                finally
                {
                    reader.Close();
                }
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Test]
        public void AuxiliaryTextCanBeReplacedOnACopy()
        {
            var annotator = new Annotator { Name = "atr", Stat = Stat.Read };
            annotator.Open("data/100s");
            Annotation first;
            try
            {
                first = annotator.ReadNext();
                var copy = first;
                copy.Aux = "edited";
                Assert.That(copy.Aux, Is.EqualTo("edited"));

                Assert.Throws<ArgumentOutOfRangeException>(() => copy.Aux = new string('x', 256));
                Assert.That(copy.Aux, Is.EqualTo("edited"));
                copy.Aux = null;
                Assert.That(copy.Aux, Is.Empty);
            }
            finally
            {
                annotator.Close();
            }

            Assert.That(first.Aux, Is.EqualTo("(N\0"));
        }

        [Test]
        public void AuxiliaryTextSurvivesReuseOfTheNativeReadBuffer()
        {
            string directory = $"wfdb-aux-{Guid.NewGuid():N}";
            Directory.CreateDirectory(directory);
            string record = $"{directory}/auxdata";
            string expected = new string('a', 253) + "\0Z";
            string later = new string('b', 255);

            try
            {
                var annotator = new Annotator { Name = "aux", Stat = Stat.Write };
                Assert.That(PInvoke.annopen(record, ref annotator, 1), Is.Zero);
                var annotation = new Annotation { Time = 1, Type = AnnotationCode.Note, Aux = expected };
                Assert.That(PInvoke.putann(0, ref annotation), Is.Zero);

                annotation.Aux = later;
                for (int sample = 2; sample <= 8; sample++)
                {
                    annotation.Time = sample;
                    Assert.That(PInvoke.putann(0, ref annotation), Is.Zero);
                }
                Assert.That(PInvoke.annopen(string.Empty, null, 0), Is.Zero);

                annotator.Stat = Stat.Read;
                Assert.That(PInvoke.annopen(record, ref annotator, 1), Is.Zero);
                var first = new Annotation();
                Assert.That(PInvoke.getann(0, ref first), Is.Zero);
                Assert.That(first.Aux, Is.EqualTo(expected));

                for (int sample = 2; sample <= 8; sample++)
                {
                    Assert.That(PInvoke.getann(0, ref annotation), Is.Zero);
                    Assert.That(annotation.Aux, Is.EqualTo(later));
                }

                Assert.That(PInvoke.getann(0, ref annotation), Is.EqualTo(-1));
                Assert.That(PInvoke.annopen(string.Empty, null, 0), Is.Zero);
                Assert.That(first.Aux, Is.EqualTo(expected));
            }
            finally
            {
                PInvoke.wfdbquit();
                Directory.Delete(directory, recursive: true);
            }
        }

        [Test]
        public void PushedBackAuxiliaryTextSurvivesClosingAnEarlierAnnotator()
        {
            var annotators = new[]
            {
                new Annotator { Name = "atr", Stat = Stat.Read },
                new Annotator { Name = "hrv", Stat = Stat.Read }
            };

            try
            {
                Assert.That(PInvoke.annopen("data/100s", annotators, annotators.Length), Is.Zero);
                var received = new Annotation();
                Assert.That(PInvoke.getann(1, ref received), Is.Zero);
                var pushed = new Annotation { Time = 10, Type = AnnotationCode.Note, Aux = "queued note" };
                Assert.That(PInvoke.ungetann(1, ref pushed), Is.Zero);

                pushed.Aux = "another note";
                Assert.That(PInvoke.ungetann(1, ref pushed), Is.EqualTo(-1));
                PInvoke.iannclose(0);
                GC.Collect();

                Assert.That(PInvoke.getann(0, ref received), Is.Zero);
                Assert.That((int)received.Time, Is.EqualTo(10));
                Assert.That(received.Type, Is.EqualTo(AnnotationCode.Note));
                Assert.That(received.Aux, Is.EqualTo("queued note"));
            }
            finally
            {
                PInvoke.wfdbquit();
            }
        }
    }
}
