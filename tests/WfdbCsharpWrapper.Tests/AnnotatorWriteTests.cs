using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace WfdbCsharpWrapper.Test
{
    [TestFixture]
    public class AnnotatorWriteTests
    {
        private string directory;
        private string record;

        [SetUp]
        public void CreateOutputDirectory()
        {
            directory = $"wfdb-write-{Guid.NewGuid():N}";
            Directory.CreateDirectory(directory);
            record = $"{directory}/synthetic";
        }

        [TearDown]
        public void DeleteOutputDirectory()
        {
            Wfdb.Quit();
            Directory.Delete(directory, recursive: true);
        }

        [Test]
        public void WriteRoundTripsAnnotationFields()
        {
            var writer = new Annotator { Name = "notes", Stat = Stat.Write };
            var expected = new[]
            {
                new Annotation { Time = 0, Type = AnnotationCode.Normal },
                new Annotation
                {
                    Time = 120, Type = AnnotationCode.Note, SubType = 7,
                    AnnotatorNumber = 255, ChannelNumber = 3, Aux = new string('x', 255)
                },
                new Annotation { Time = 120, Type = AnnotationCode.Pvc, AnnotatorNumber = 1 },
                new Annotation { Time = 120, Type = AnnotationCode.Normal, AnnotatorNumber = 1, ChannelNumber = 2 },
                new Annotation { Time = 12_000, Type = AnnotationCode.Note, Aux = "Reviewed" }
            };

            writer.Open(record);
            foreach (var annotation in expected)
                writer.Write(annotation);
            writer.Close();

            Assert.That(ReadAnnotations("notes"), Is.EqualTo(expected.Select(Fields)));

            var nativeReader = new Annotator { Name = "notes", Stat = Stat.Read };
            Assert.That(PInvoke.annopen(record, ref nativeReader, 1), Is.Zero);
            var actual = new Annotation();
            foreach (var annotation in expected)
            {
                Assert.That(PInvoke.getann(0, ref actual), Is.Zero);
                Assert.That(Fields(actual), Is.EqualTo(Fields(annotation)));
            }
            Assert.That(PInvoke.getann(0, ref actual), Is.EqualTo(-1));
        }

        [Test]
        public void WriteRequiresAnOpenStandardOutputStream()
        {
            var annotation = new Annotation { Time = 10, Type = AnnotationCode.Normal };
            var writer = new Annotator { Name = "notes", Stat = Stat.Write };
            Assert.Throws<NotSupportedException>(() => writer.Write(annotation));

            writer.Open(record);
            writer.Close();
            Assert.Throws<NotSupportedException>(() => writer.Write(annotation));

            var reader = new Annotator { Name = "atr", Stat = Stat.Read };
            reader.Open("data/100s");
            Assert.Throws<NotSupportedException>(() => reader.Write(annotation));
            reader.Close();

            var aha = new Annotator { Name = "aha", Stat = Stat.AhaWrite };
            aha.Open(record);
            var copy = aha;
            copy.Stat = Stat.Write;
            Assert.Throws<NotSupportedException>(() => aha.Write(annotation));
            Assert.Throws<NotSupportedException>(() => copy.Write(annotation));
            aha.Close();
        }

        [Test]
        public void InvalidWritesLeaveTheStreamUsable()
        {
            var writer = new Annotator { Name = "notes", Stat = Stat.Write };
            writer.Open(record);
            var copy = writer;
            var first = new Annotation { Time = 20, Type = AnnotationCode.Normal, ChannelNumber = 2 };
            var next = new Annotation { Time = 20, Type = AnnotationCode.Note, ChannelNumber = 3 };

            Assert.Throws<ArgumentOutOfRangeException>(() => writer.Write(new Annotation { Time = -1, Type = AnnotationCode.Note }));
            Assert.Throws<ArgumentOutOfRangeException>(() => writer.Write(new Annotation { Time = 5 }));
            writer.Write(first);
            Assert.Throws<ArgumentException>(() => copy.Write(first));
            Assert.Throws<ArgumentException>(() => copy.Write(new Annotation { Time = 10, Type = AnnotationCode.Note, ChannelNumber = 9 }));
            Assert.Throws<ArgumentException>(() => copy.Write(new Annotation { Time = 20, Type = AnnotationCode.Note, ChannelNumber = 1 }));
            copy.Write(next);
            writer.Close();

            Assert.That(ReadAnnotations("notes"), Is.EqualTo(new[] { Fields(first), Fields(next) }));
        }

        [Test]
        public void ClosingAnEarlierOutputKeepsTheRemainingWriterOnItsFile()
        {
            var first = new Annotator { Name = "notes", Stat = Stat.Write };
            var second = new Annotator { Name = "extra", Stat = Stat.Write };
            Annotator.OpenAll(new[] { first, second }, record);

            first.Write(new Annotation { Time = 90, Type = AnnotationCode.Normal });
            second.Write(new Annotation { Time = 10, Type = AnnotationCode.Normal });
            first.Close();
            second.Write(new Annotation { Time = 20, Type = AnnotationCode.Pvc });
            second.Close();

            Assert.That(ReadAnnotations("notes").Select(annotation => annotation.Time), Is.EqualTo(new[] { 90 }));
            Assert.That(ReadAnnotations("extra").Select(annotation => annotation.Time), Is.EqualTo(new[] { 10, 20 }));
        }

        [Test]
        public void FailedBatchOpenLeavesPreviouslyOpenWriterUsable()
        {
            var writer = new Annotator { Name = "notes", Stat = Stat.Write };
            var partial = new Annotator { Name = "extra", Stat = Stat.Write };
            var missing = new Annotator { Name = "missing", Stat = Stat.Read };
            writer.Open(record);

            Assert.Throws<InvalidOperationException>(() => Annotator.OpenAll(new[] { partial, missing }, $"+{record}"));
            Assert.That(partial.IsOpen, Is.False);
            writer.Write(new Annotation { Time = 80, Type = AnnotationCode.Normal });
            partial.Open(record);
            partial.Write(new Annotation { Time = 30, Type = AnnotationCode.Pvc });
            writer.Close();
            partial.Close();

            Assert.That(ReadAnnotations("notes").Select(annotation => annotation.Time), Is.EqualTo(new[] { 80 }));
            Assert.That(ReadAnnotations("extra").Select(annotation => annotation.Time), Is.EqualTo(new[] { 30 }));
        }

        [Test]
        public void QuitFinalizesTheFileAndAllowsTheWriterToReopen()
        {
            var writer = new Annotator { Name = "notes", Stat = Stat.Write };
            writer.Open(record);
            writer.Write(new Annotation { Time = 50, Type = AnnotationCode.Normal });
            Wfdb.Quit();

            Assert.That(writer.IsOpen, Is.False);
            Assert.That(ReadAnnotations("notes").Select(annotation => annotation.Time), Is.EqualTo(new[] { 50 }));

            writer.Open(record);
            writer.Write(new Annotation { Time = 10, Type = AnnotationCode.Pvc });
            writer.Close();
            Assert.That(ReadAnnotations("notes").Select(annotation => annotation.Time), Is.EqualTo(new[] { 10 }));
        }

        [Test]
        public void ReplacingAnnotationStreamsFinalizesThePreviousOutput()
        {
            var previous = new Annotator { Name = "notes", Stat = Stat.Write };
            var replacement = new Annotator { Name = "extra", Stat = Stat.Write };
            previous.Open(record);
            previous.Write(new Annotation { Time = 20, Type = AnnotationCode.Normal });

            Annotator.OpenAll(new[] { replacement }, record);

            Assert.That(previous.IsOpen, Is.False);
            replacement.Write(new Annotation { Time = 10, Type = AnnotationCode.Pvc });
            replacement.Close();

            Assert.That(ReadAnnotations("notes").Select(annotation => annotation.Time), Is.EqualTo(new[] { 20 }));
            Assert.That(ReadAnnotations("extra").Select(annotation => annotation.Time), Is.EqualTo(new[] { 10 }));
        }

        private (int Time, byte Type, byte SubType, byte Number, byte Channel, string Aux)[] ReadAnnotations(string name)
        {
            var reader = new Annotator { Name = name, Stat = Stat.Read };
            reader.Open(record);
            try
            {
                return reader.ReadNext(20).Select(Fields).ToArray();
            }
            finally
            {
                reader.Close();
            }
        }

        private static (int Time, byte Type, byte SubType, byte Number, byte Channel, string Aux) Fields(Annotation annotation)
        {
            return ((int)annotation.Time, annotation.Type, annotation.SubType,
                annotation.AnnotatorNumber, annotation.ChannelNumber, annotation.Aux);
        }
    }
}
