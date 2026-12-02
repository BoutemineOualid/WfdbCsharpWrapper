using System;

namespace WfdbCsharpWrapper.Examples
{
    // WFDB Programmer's Guide, Example 1 (WFDB 10.7.0 examples/example1.c).
    internal static class Example1
    {
        internal static int Run(string[] args)
        {
            if (args.Length != 3)
                return ExampleIo.Usage("example1 <record> <input-annotator> <output-annotator>");
            if (string.Equals(args[1], args[2], StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose a different output annotator.");

            ExampleIo.OpenAnnotations(args[0],
                new Annotator { Name = args[1], Stat = Stat.Read },
                new Annotator { Name = args[2], Stat = Stat.Write });

            foreach (var annotation in ExampleIo.ReadAnnotations())
            {
                if (!annotation.Type.IsQrs)
                    continue;
                var beat = annotation;
                beat.Type = AnnotationCode.Normal;
                ExampleIo.WriteAnnotation(beat);
            }
            return 0;
        }
    }
}
