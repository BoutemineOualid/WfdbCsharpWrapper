using System;
using System.Linq;

namespace WfdbCsharpWrapper.Examples
{
    // WFDB Programmer's Guide, Example 9 (WFDB 10.7.0 examples/example9.c).
    internal static class Example9
    {
        internal static int Run(string[] args)
        {
            if (args.Length is < 2 or > 5)
                return ExampleIo.Usage("example9 <annotator> <record> [beat-type [from [to]]]");

            using var record = new Record(args[1]);
            record.Open();
            ExampleIo.OpenAnnotations(args[1], new Annotator { Name = args[0], Stat = Stat.Read });
            int halfWindow = Time.Parse("0.05");
            int window = 2 * halfWindow + 1;
            var beatType = args.Length > 2 ? AnnotationCode.Parse(args[2]) : AnnotationCode.Normal;
            int from = args.Length > 3 ? Math.Abs((int)Time.Parse(args[3])) : 0;
            int to = args.Length > 4 ? Math.Abs((int)Time.Parse(args[4])) : 0;
            int length = record[0].NumberOfSamples;
            if (length > 0)
                to = to == 0 ? length : Math.Min(to, length);
            int stop = to > 0 ? to - halfWindow : int.MaxValue;

            int channels = record.Signals.Count();
            var baseline = new Sample[channels];
            var sums = new long[window, channels];
            int beats = 0;
            foreach (var annotation in ExampleIo.ReadAnnotations())
            {
                int time = annotation.Time;
                if (time >= stop)
                    break;
                if (time < from || time <= halfWindow || annotation.Type != beatType)
                    continue;

                if (PInvoke.isigsettime(time - halfWindow - 1) < 0 ||
                    PInvoke.getvec(baseline) <= 0)
                    break;
                var samples = record.GetSamples(window);
                if (samples.Count != window)
                    break;

                for (int offset = 0; offset < window; offset++)
                {
                    var vector = samples[offset];
                    for (int channel = 0; channel < channels; channel++)
                        sums[offset, channel] += (long)vector[channel].Adu - baseline[channel].Adu;
                }
                beats++;
            }

            if (beats == 0)
                throw new ArgumentException($"No complete windows around '{beatType}' beats were found.");

            Console.WriteLine($"Average of {beats} `{beatType}' beats:");
            var values = new string[channels];
            for (int offset = 0; offset < window; offset++)
            {
                for (int channel = 0; channel < channels; channel++)
                    values[channel] = FormattableString.Invariant($"{(double)sums[offset, channel] / beats:G6}");
                Console.WriteLine(string.Join('\t', values));
            }
            return 0;
        }
    }
}
