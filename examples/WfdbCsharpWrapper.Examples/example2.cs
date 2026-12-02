namespace WfdbCsharpWrapper.Examples
{
    // WFDB Programmer's Guide, Example 2 (WFDB 10.7.0 examples/example2.c).
    internal static class Example2
    {
        internal static int Run(string[] args)
        {
            if (args.Length != 1)
                return ExampleIo.Usage("example2 <record>");

            ExampleIo.OpenAnnotations(args[0],
                new Annotator { Name = "atr", Stat = Stat.Read },
                new Annotator { Name = "aha", Stat = Stat.AhaWrite });

            foreach (var annotation in ExampleIo.ReadAnnotations())
                ExampleIo.WriteAnnotation(annotation);
            return 0;
        }
    }
}
