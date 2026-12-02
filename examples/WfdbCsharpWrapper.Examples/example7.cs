using System;
using System.Globalization;
using System.Linq;

namespace WfdbCsharpWrapper.Examples
{
    // WFDB Programmer's Guide, Example 7 (WFDB 10.7.0 examples/example7.c).
    internal static class Example7
    {
        internal static int Run(string[] args)
        {
            if (args.Length < 4)
                return ExampleIo.Usage("example7 <input-record> <output-record> <start> <duration> [coefficients ...]");

            double[] coefficients = args.Length == 4
                ? [1.0]
                : Array.ConvertAll(args[4..], value => double.Parse(value, CultureInfo.InvariantCulture));
            using var input = new Record(args[0]);
            input.Open();
            int start = Math.Abs((int)Time.Parse(args[2]));
            int length = Time.Parse(args[3]);
            if (length < 1)
                throw new ArgumentException("Specify a positive duration.");
            PInvoke.sample(0, start);
            if (PInvoke.sample_valid() == 0)
                throw new ArgumentException("The start time is outside the record.");

            using var output = Record.Create(args[1], input.SamplingFrequency);
            int channels = input.Signals.Count();
            var filtered = new int[channels];
            for (int channel = 0; channel < channels; channel++)
                output.AddSignal(SignalStorageFormat.Sf16Bit, group: channel);

            long end = (long)start + length;
            for (long time = start; time < end && PInvoke.sample_valid() != 0; time++)
            {
                for (int channel = 0; channel < channels; channel++)
                {
                    double total = 0;
                    for (int tap = 0; tap < coefficients.Length; tap++)
                        if (coefficients[tap] != 0)
                            total += coefficients[tap] * PInvoke.sample(channel, time + tap);
                    filtered[channel] = checked((int)total);
                }
                output.WriteFrame(filtered);
            }
            output.Save();
            return 0;
        }
    }
}
