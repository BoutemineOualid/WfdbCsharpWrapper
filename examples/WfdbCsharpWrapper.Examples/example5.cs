using System;
using System.Linq;

namespace WfdbCsharpWrapper.Examples
{
    // WFDB Programmer's Guide, Example 5 (WFDB 10.7.0 examples/example5.c).
    internal static class Example5
    {
        internal static int Run(string[] args)
        {
            if (args.Length != 1)
                return ExampleIo.Usage("example5 <record>");

            using var record = new Record(args[0]);
            record.Open();
            Console.WriteLine($"Record {record.Name}");
            Console.WriteLine($"Starting time: {Time.Zero}");
            Console.WriteLine(FormattableString.Invariant($"Sampling frequency: {record.SamplingFrequency.Value:G6} Hz"));
            Console.WriteLine($"{record.Signals.Count()} signals");
            foreach (var signal in record.Signals)
            {
                string gain = signal.Gain.Value == 0
                    ? FormattableString.Invariant($"uncalibrated; assume {Gain.DefaultGain.Value:G6}")
                    : FormattableString.Invariant($"{signal.Gain.Value:G6}");
                string buffering = signal.BlockSize == 0 ? "can be unbuffered" : $"{signal.BlockSize}-byte blocks";

                Console.WriteLine($"Group {(int)signal.Group}, Signal {signal.Number}:");
                Console.WriteLine($" File: {signal.FileName}");
                Console.WriteLine($" Description: {signal.Description}");
                Console.WriteLine($" Gain: {gain} adu/{signal.Units ?? "mV"}");
                Console.WriteLine($" Initial value: {signal.InitValue.Adu}");
                Console.WriteLine($" Storage format: {(int)signal.Format}");
                Console.WriteLine($" I/O: {buffering}");
                Console.WriteLine($" ADC resolution: {signal.AdcResolution} bits");
                Console.WriteLine($" ADC zero: {signal.AdcZero}");
                if (signal.NumberOfSamples > 0)
                {
                    Console.WriteLine($" Length: {(Time)signal.NumberOfSamples} ({signal.NumberOfSamples} sample intervals)");
                    Console.WriteLine($" Checksum: {signal.CheckSum}");
                }
                else
                    Console.WriteLine(" Length undefined");
            }
            return 0;
        }
    }
}
