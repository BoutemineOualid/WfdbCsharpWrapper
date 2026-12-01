using System;

namespace WfdbCsharpWrapper.Examples
{
    /// <summary>Writes standard annotations as a companion to the exgetann example.</summary>
    internal static class ExPutAnn
    {
        internal static int Run(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine("Usage: exputann <record> <output-annotator>");
                return 1;
            }

            var output = new Annotator { Name = args[1], Stat = Stat.Write };
            output.Open(args[0]);
            try
            {
                output.Write(new Annotation { Time = 1, Type = AnnotationCode.Note, Aux = "Start of review" });
                output.Write(new Annotation { Time = 5, Type = AnnotationCode.Note, Aux = "Reviewed" });
            }
            finally
            {
                output.Close();
            }
            return 0;
        }
    }
}
