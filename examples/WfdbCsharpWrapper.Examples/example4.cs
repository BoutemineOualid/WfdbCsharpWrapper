using System;

namespace WfdbCsharpWrapper.Examples
{
    // WFDB Programmer's Guide, Example 4 (WFDB 10.7.0 examples/example4.c).
    internal static class Example4
    {
        internal static int Run(string[] args)
        {
            if (args.Length != 2)
                return ExampleIo.Usage("example4 <annotator> <record>");

            double frequency = Frequency.GetFrequency(args[1]).Value;
            int longestInterval = checked((int)(3 * frequency));
            if (longestInterval < 1)
                throw new ArgumentException("The record must specify a positive sampling frequency.");

            ExampleIo.OpenAnnotations(args[1], new Annotator { Name = args[0], Stat = Stat.Read });
            var bins = new long[longestInterval + 1];
            int? previousBeat = null;
            foreach (var annotation in ExampleIo.ReadAnnotations())
            {
                if (!annotation.Type.IsQrs)
                    continue;
                int time = annotation.Time;
                if (previousBeat is int previous)
                    bins[(int)Math.Min(longestInterval, (long)time - previous)]++;
                previousBeat = time;
            }

            for (int interval = 1; interval <= longestInterval; interval++)
            {
                string suffix = interval == longestInterval ? " (or longer)" : "";
                Console.WriteLine($"{bins[interval],4} {((Time)interval).ToMSString()}{suffix}");
            }
            return 0;
        }
    }
}
