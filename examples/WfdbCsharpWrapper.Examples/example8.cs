using System;

namespace WfdbCsharpWrapper.Examples
{
    /// <summary>Creates a record from generated samples, following Example 8 of the WFDB Programmer's Guide.</summary>
    internal static class Example8
    {
        internal static int Run(string[] args)
        {
            if (args.Length != 1)
            {
                Console.Error.WriteLine("Usage: example8 <output-record>");
                return 1;
            }

            using var output = Record.Create(args[0], 250);
            output.AddSignal();
            output.AddSignal();
            for (int i = 0; i < 10; i++)
                output.WriteFrame([100 + i, -100 - i]);
            output.Save();
            return 0;
        }
    }
}
