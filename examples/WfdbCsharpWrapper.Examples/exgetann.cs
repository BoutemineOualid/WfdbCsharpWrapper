/*_______________________________________________________________________________
 * wfdbcsharpwrapper:
 * ------------------
 * A .NET library that encapsulates the wfdb library.
 * Copyright Oualid BOUTEMINE, 2009-2026
 * Contact: boutemine.oualid@hotmail.com
 * Project web page: https://github.com/BoutemineOualid/WfdbCsharpWrapper
 * Code Documentation : From WFDB Programmer's Guide BY George B. Moody
 * wfdb: 
 * -----
 * a library for reading and writing annotated waveforms (time series data)
 * Copyright (C) 1999 George B. Moody

 * This library is free software; you can redistribute it and/or modify it under
 * the terms of the GNU Library General Public License as published by the Free
 * Software Foundation; either version 2 of the License, or (at your option) any
 * later version.

 * This library is distributed in the hope that it will be useful, but WITHOUT ANY
 * WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
 * PARTICULAR PURPOSE.  See the GNU Library General Public License for more
 * details.

 * You should have received a copy of the GNU Library General Public License along
 * with this library; if not, write to the Free Software Foundation, Inc., 59
 * Temple Place - Suite 330, Boston, MA 02111-1307, USA.

 * You may contact the author by e-mail (george@mit.edu) or postal mail
 * (MIT Room E25-505A, Cambridge, MA 02139 USA).  For updates to this software,
 * please visit PhysioNet (http://www.physionet.org/).
 * _______________________________________________________________________________
 */

using System;
using System.IO;
using System.Linq;

namespace WfdbCsharpWrapper.Examples
{
    internal static class ExGetAnn
    {
        internal static int Run(string[] args)
        {
            if (args.Length is < 2 or > 4)
                return ExampleIo.Usage("exgetann <annotator> <record> [count [start-sample]]");

            int count = args.Length > 2 ? ExampleIo.ParseSampleCount(args[2]) : 10;
            int start = args.Length > 3 ? ExampleIo.ParseSamplePosition(args[3]) : 0;
            var annotator = new Annotator { Name = args[0], Stat = Stat.Read };

            Console.WriteLine("PInvoke.getann");
            ExampleIo.OpenAnnotations(args[1], annotator);
            if (start != 0 && PInvoke.iannsettime(start) < 0)
                throw new IOException(Wfdb.LastErrorMessage);
            foreach (var annotation in ExampleIo.ReadAnnotations().Take(count))
                Print(annotation);
            ExampleIo.Close();

            Console.WriteLine("Annotator.ReadNext");
            annotator.Open(args[1]);
            try
            {
                if (start != 0)
                    annotator.Seek((Time)start);
                foreach (var annotation in annotator.ReadNext(count))
                    Print(annotation);
            }
            finally
            {
                annotator.Close();
            }
            return 0;
        }

        private static void Print(Annotation annotation) =>
            Console.WriteLine($"{(int)annotation.Time}\t{annotation.Type}\t{annotation.ChannelNumber}\t{annotation.Aux?.Split('\0', 2)[0]}");
    }
}
