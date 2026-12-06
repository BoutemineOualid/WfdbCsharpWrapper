using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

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
            OpenSignals(record, null, count);
            return count;
        }

        internal static Signal[] OpenSignalDescriptors(string record)
        {
            int count = Signal.GetSignalsCount(record);
            var descriptors = new Signal[count];
            OpenSignals(record, descriptors, count);
            return descriptors;
        }

        private static void OpenSignals(string record, Signal[] descriptors, int count)
        {
            nativeSession = true;
            if (count < 1)
                throw new IOException("The record contains no signals.");
            if (PInvoke.isigopen(record, descriptors, count) != count)
                throw new IOException(Wfdb.LastErrorMessage);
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
            {
                Wfdb.Quit();
                nativeSession = false;
            }
        }

        internal static int ParseSampleCount(string value)
        {
            int count = int.Parse(value, CultureInfo.InvariantCulture);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
            return count;
        }

        internal static int ParseSamplePosition(string value)
        {
            int position = int.Parse(value, CultureInfo.InvariantCulture);
            ArgumentOutOfRangeException.ThrowIfNegative(position);
            return position;
        }

        internal static void SeekSignals(int position)
        {
            if (PInvoke.isigsettime(position) < 0)
                throw new IOException(Wfdb.LastErrorMessage);
        }

        internal static void PrintNativeVectors(int channels, int count)
        {
            var vector = new Sample[channels];
            for (int index = 0; index < count; index++)
            {
                int status = PInvoke.getvec(vector);
                if (status == -1)
                    break;
                if (status <= 0)
                    throw new IOException(Wfdb.LastErrorMessage);
                PrintVector(vector);
            }
        }

        internal static void PrintVector(Sample[] vector) =>
            Console.WriteLine(string.Join('\t', vector.Select(sample => sample.Adu)));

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
