using System;
using System.IO;

namespace WfdbCsharpWrapper.Examples
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 0 || args[0] is "--help" or "-h")
            {
                Console.WriteLine("Usage: <command> [arguments]");
                Console.WriteLine("Guide examples: example1 through example10");
                Console.WriteLine("Utilities: exannstr, exgetann, exgetvec, exputann, exputvec, pgain, psamples, psamplex, wfdbversion");
                return 0;
            }

            try
            {
                string[] parameters = args[1..];
                return args[0] switch
                {
                    "example1" => Example1.Run(parameters),
                    "example2" => Example2.Run(parameters),
                    "example3" => Example3.Run(parameters),
                    "example4" => Example4.Run(parameters),
                    "example5" => Example5.Run(parameters),
                    "example6" => Example6.Run(parameters),
                    "example7" => Example7.Run(parameters),
                    "example8" => Example8.Run(parameters),
                    "example9" => Example9.Run(parameters),
                    "example10" => Example10.Run(parameters),
                    "exannstr" => ExAnnStr.Run(parameters),
                    "exgetann" => ExGetAnn.Run(parameters),
                    "exgetvec" => ExGetVec.Run(parameters),
                    "exputvec" => ExPutVec.Run(parameters),
                    "exputann" => ExPutAnn.Run(parameters),
                    "pgain" => PGain.Run(parameters),
                    "psamples" => PSamples.Run(parameters),
                    "psamplex" => PSamplex.Run(parameters),
                    "wfdbversion" => WfdbVersion.Run(parameters),
                    _ => ExampleIo.Usage("<command> [arguments]. Run with --help to list commands.")
                };
            }
            catch (Exception error) when (error is ArgumentException or IOException or
                InvalidOperationException or FormatException or OverflowException or DllNotFoundException or
                EntryPointNotFoundException or NotSupportedException)
            {
                Console.Error.WriteLine(error.Message);
                return 2;
            }
            finally
            {
                ExampleIo.Close();
            }
        }
    }
}
