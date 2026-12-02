using System;
using System.Globalization;
using System.IO;

namespace WfdbCsharpWrapper.Examples
{
    // WFDB Programmer's Guide, Example 10 (WFDB 10.7.0 examples/example10.c).
    internal static class Example10
    {
        internal static int Run(string[] args)
        {
            if (args.Length is < 1 or > 2)
                return ExampleIo.Usage("example10 <record> [threshold-microvolts]");

            int threshold = args.Length == 2 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 1000;
            int channels = ExampleIo.OpenSignals(args[0]);
            ExampleIo.OpenAnnotations(args[0], new Annotator { Name = "qrs", Stat = Stat.Write });
            double frequency = PInvoke.sampfreq(null);
            if ((frequency is < 240 or > 260) && PInvoke.SetInputFrequency(250) < 0)
                throw new IOException(Wfdb.LastErrorMessage);

            int minimumSlope = PInvoke.muvadu(0, threshold);
            if (minimumSlope < 1)
                minimumSlope = PInvoke.muvadu(0, 1000);
            int maximumCriterion = 10 * minimumSlope;
            int slopeCriterion = maximumCriterion;
            int shortWindow = PInvoke.strtim("0.16");
            int longWindow = PInvoke.strtim("0.2");
            int criterionInterval = PInvoke.strtim("2");
            int elapsed = 0;
            int slopes = 0;
            int peakSlope = 0;
            int sign = 0;
            int deadline = 0;
            int start = 0;
            var vector = new Sample[channels];
            var history = new int[10];
            int status = PInvoke.getvec(vector);
            if (status > 0)
                Array.Fill(history, vector[0].Adu);

            while (status > 0)
            {
                history[0] = vector[0].Adu;
                int filter = history[0] + 4 * history[1] + 6 * history[2] + 4 * history[3] + history[4]
                    - history[5] - 4 * history[6] - 6 * history[7] - 4 * history[8] - history[9];
                int magnitude = Math.Abs(filter);

                if (elapsed % criterionInterval == 0)
                {
                    if (slopes == 0)
                        slopeCriterion = Math.Max(minimumSlope, slopeCriterion - (slopeCriterion >> 4));
                    else if (slopes >= 5)
                        slopeCriterion = Math.Min(maximumCriterion, slopeCriterion + (slopeCriterion >> 4));
                }
                if (slopes == 0 && magnitude > slopeCriterion)
                {
                    slopes = 1;
                    deadline = shortWindow;
                    sign = Math.Sign(filter);
                    start = elapsed;
                }
                if (slopes > 0)
                {
                    if (filter * sign < -slopeCriterion)
                    {
                        sign = -sign;
                        slopes++;
                        deadline = slopes > 4 ? longWindow : shortWindow;
                    }
                    else if (filter * sign > slopeCriterion)
                        peakSlope = Math.Max(peakSlope, magnitude);

                    if (deadline-- < 0)
                    {
                        int time = PInvoke.strtim("i") - (elapsed - start) - 4;
                        if (slopes is >= 2 and <= 4)
                        {
                            slopeCriterion += ((peakSlope >> 2) - slopeCriterion) >> 3;
                            slopeCriterion = Math.Clamp(slopeCriterion, minimumSlope, maximumCriterion);
                            ExampleIo.WriteAnnotation(new Annotation { Time = time, Type = AnnotationCode.Normal });
                            elapsed = 0;
                        }
                        else if (slopes >= 5)
                            ExampleIo.WriteAnnotation(new Annotation { Time = time, Type = AnnotationCode.Arfct });
                        slopes = 0;
                    }
                }

                Array.Copy(history, 0, history, 1, history.Length - 1);
                elapsed++;
                status = PInvoke.getvec(vector);
            }

            if (status != -1)
                throw new IOException(Wfdb.LastErrorMessage);
            return 0;
        }
    }
}
