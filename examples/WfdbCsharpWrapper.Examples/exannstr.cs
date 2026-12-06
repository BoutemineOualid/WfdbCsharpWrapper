using System;
using System.Runtime.InteropServices;

namespace WfdbCsharpWrapper.Examples
{
    internal static class ExAnnStr
    {
        internal static int Run(string[] args)
        {
            if (args.Length != 0)
                return ExampleIo.Usage("exannstr");

            Console.WriteLine("Code\tNative mnemonic\tManaged mnemonic\tNative description\tManaged description");
            for (int code = 1; code <= AnnotationCode.ACMax; code++)
            {
                var annotation = (AnnotationCode)(byte)code;
                string mnemonic = Marshal.PtrToStringAnsi(PInvoke.annstr(code));
                string description = Marshal.PtrToStringAnsi(PInvoke.anndesc(code));
                Console.WriteLine($"{code}\t{mnemonic}\t{annotation}\t{description}\t{annotation.Description}");
            }
            return 0;
        }
    }
}
