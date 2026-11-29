using System;
using System.IO;
using NUnit.Framework;

namespace WfdbCsharpWrapper.Test
{
    [TestFixture]
    public class AnnotationTests
    {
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
