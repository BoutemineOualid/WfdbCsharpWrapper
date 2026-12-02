using System;
using System.IO;
using NUnit.Framework;

namespace WfdbCsharpWrapper.Test
{
    [TestFixture]
    public class SignalBufferTests
    {
        [Test]
        public void PutvecAndGetframeUseEverySampleInSignalOrder()
        {
            string record = $"wfdb-buffer-{Guid.NewGuid():N}";
            string dataFile = $"{record}.dat";
            string headerFile = $"{record}.hea";

            try
            {
                // The first signal has two samples per frame. The second has one.
                File.WriteAllText(headerFile,
                    $"{record} 2 125 0\n{dataFile} 16x2 200 16 0 0 0 0 A\n{dataFile} 16 200 16 0 0 0 0 B\n");
                Assert.That(PInvoke.osigopen(record, null, 2), Is.EqualTo(2));
                Assert.That(PInvoke.wfdbputprolog("WF", 2, 0), Is.Zero);
                Assert.That(PInvoke.putvec([291, -2, -300]), Is.EqualTo(2));
                Assert.That(PInvoke.putvec([-10, 250, 2048]), Is.EqualTo(2));
                Assert.That(PInvoke.newheader(record), Is.Zero);
                Assert.That(PInvoke.osigfopen(null, 0), Is.Zero);
                Assert.That(File.ReadAllBytes(dataFile), Is.EqualTo(new byte[]
                {
                    0x57, 0x46,
                    0x23, 0x01, 0xfe, 0xff, 0xd4, 0xfe,
                    0xf6, 0xff, 0xfa, 0x00, 0x00, 0x08
                }));

                var signals = new Signal[2];
                Assert.That(PInvoke.isigopen(record, signals, signals.Length), Is.EqualTo(2));
                Assert.That(PInvoke.wfdbgetstart(0), Is.EqualTo(2));
                Assert.That(signals[0].SamplesPerFrame, Is.EqualTo(2));
                Assert.That(signals[1].SamplesPerFrame, Is.EqualTo(1));

                var frame = new int[3];
                Assert.That(PInvoke.getframe(frame), Is.EqualTo(2));
                Assert.That(frame, Is.EqualTo(new[] { 291, -2, -300 }));
                Assert.That(PInvoke.getframe(frame), Is.EqualTo(2));
                Assert.That(frame, Is.EqualTo(new[] { -10, 250, 2048 }));
                Assert.That(PInvoke.getframe(frame), Is.EqualTo(-1));
            }
            finally
            {
                Wfdb.Quit();
                File.Delete(headerFile);
                File.Delete(dataFile);
            }
        }
    }
}
