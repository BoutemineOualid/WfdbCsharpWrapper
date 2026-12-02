using System;
using System.Collections.Generic;
using System.IO;

namespace WfdbCsharpWrapper.Examples
{
    internal static class ExampleIo
    {
        private static bool nativeSession;

        internal static int Usage(string command)
        {
            Console.Error.WriteLine($"Usage: {command}");
            return 1;
        }

        internal static int OpenSignals(string record)
        {
            int count = Signal.GetSignalsCount(record);
            nativeSession = true;
            if (count < 1 || PInvoke.isigopen(record, null, count) != count)
                throw new IOException(Wfdb.LastErrorMessage);
            return count;
        }

        internal static void OpenAnnotations(string record, params Annotator[] annotators)
        {
            int status = PInvoke.annopen(record, annotators, annotators.Length);
            nativeSession = true;
            if (status < 0)
                throw new IOException(Wfdb.LastErrorMessage);
        }

        internal static void Close()
        {
            if (nativeSession)
                Wfdb.Quit();
        }

        internal static IEnumerable<Annotation> ReadAnnotations()
        {
            while (true)
            {
                var annotation = new Annotation();
                int status = PInvoke.getann(0, ref annotation);
                if (status == -1)
                    yield break;
                if (status != 0)
                    throw new IOException(Wfdb.LastErrorMessage);
                yield return annotation;
            }
        }

        internal static void WriteAnnotation(Annotation annotation)
        {
            if (PInvoke.putann(0, ref annotation) != 0)
                throw new IOException(Wfdb.LastErrorMessage);
        }
    }
}
