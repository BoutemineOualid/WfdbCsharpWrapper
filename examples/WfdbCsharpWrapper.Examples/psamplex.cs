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
using System.Globalization;
using System.IO;

namespace WfdbCsharpWrapper.Examples
{
    internal static class PSamplex
    {
        internal static int Run(string[] args)
        {
            if (args.Length is < 2 or > 4)
                return ExampleIo.Usage("psamplex <record> <frequency-hz> [start [duration]]");

            double frequency = double.Parse(args[1], CultureInfo.InvariantCulture);
            if (!double.IsFinite(frequency) || frequency <= 0)
                throw new ArgumentException("Specify a finite, positive input frequency.");
            string startTime = args.Length > 2 ? args[2] : "1";
            string duration = args.Length > 3 ? args[3] : "1";

            Console.WriteLine("PInvoke.getvec");
            int channels = ExampleIo.OpenSignals(args[0]);
            SetFrequency(frequency);
            (int start, int count) = GetRange(startTime, duration);
            ExampleIo.SeekSignals(start);
            ExampleIo.PrintNativeVectors(channels, count);
            ExampleIo.Close();

            Console.WriteLine("Record.GetSamples");
            using var record = new Record(args[0]);
            record.Open();
            SetFrequency(frequency);
            (start, count) = GetRange(startTime, duration);
            record.Seek(start);
            foreach (var vector in record.GetSamples(count))
                ExampleIo.PrintVector(vector);
            return 0;
        }

        private static void SetFrequency(double frequency)
        {
            if (frequency != PInvoke.sampfreq(null) && PInvoke.SetInputFrequency(frequency) < 0)
                throw new IOException(Wfdb.LastErrorMessage);
        }

        private static (int Start, int Count) GetRange(string startTime, string duration)
        {
            int start = Time.Parse(startTime);
            int count = Time.Parse(duration);
            if (start < 0 || count < 1)
                throw new ArgumentException("Specify a nonnegative start and a positive duration.");
            return (start, count);
        }
    }
}
