using System;

namespace WfdbCsharpWrapper.Examples
{
    /// <summary>Adapts the WFDB exputvec example to copy up to ten frames with their original format.</summary>
    internal static class ExPutVec
    {
        internal static int Run(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine("Usage: exputvec <input-record> <output-record>");
                return 1;
            }

            using var input = new Record(args[0]);
            input.Open();
            using var output = input.CreateOutput(args[1]);
            foreach (var frame in input.GetFrames(10))
                output.WriteFrame(frame);
            output.Save();
            return 0;
        }
    }
}
