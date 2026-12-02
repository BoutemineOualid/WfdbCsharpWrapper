using System;
using System.IO;

namespace WfdbCsharpWrapper.Examples
{
    // WFDB Programmer's Guide, Example 6 (WFDB 10.7.0 examples/example6.c).
    internal static class Example6
    {
        internal static int Run(string[] args)
        {
            if (args.Length is < 1 or > 2)
                return ExampleIo.Usage("example6 <input-record> [output-record]");
            string output = args.Length == 2 ? args[1] : "dif";
            if (output != Path.GetFileName(output) || File.Exists(output + ".hea"))
                throw new ArgumentException("Choose a new output record name in the working directory.");

            int channels = ExampleIo.OpenSignals(args[0]);
            var definitions = new Signal[channels];
            var previous = new int[channels];
            var difference = new int[channels];
            var input = new Sample[channels];

            for (int channel = 0; channel < channels; channel++)
            {
                string file = FormattableString.Invariant($"{output}_{channel}.dat");
                if (File.Exists(file))
                    throw new IOException($"Output file already exists: {file}");
                definitions[channel] = new Signal
                {
                    FileName = file,
                    Description = FormattableString.Invariant($"Channel {channel + 1}"),
                    Format = SignalStorageFormat.Sf8Bit,
                    Group = channel,
                    SamplesPerFrame = 1,
                    AdcResolution = 12
                };
            }

            if (PInvoke.osigfopen(definitions, channels) != channels)
                throw new IOException(Wfdb.LastErrorMessage);
            for (int frame = 0; frame < 1000; frame++)
            {
                int status = PInvoke.getvec(input);
                if (status == -1)
                    break;
                if (status <= 0)
                    throw new IOException(Wfdb.LastErrorMessage);
                for (int channel = 0; channel < channels; channel++)
                {
                    difference[channel] = previous[channel] - input[channel].Adu;
                    previous[channel] = input[channel].Adu;
                }

                // Format 8 reports clipping as status 0 and still writes the frame.
                if (PInvoke.putvec(difference) < 0)
                    throw new IOException(Wfdb.LastErrorMessage);
            }

            if (PInvoke.newheader(output) != 0 || PInvoke.osigfopen(null, 0) != 0)
                throw new IOException(Wfdb.LastErrorMessage);
            return 0;
        }
    }
}
