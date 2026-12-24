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

namespace WfdbCsharpWrapper.Examples
{
    internal static class PGain
    {
        internal static int Run(string[] args)
        {
            if (args.Length != 1)
                return ExampleIo.Usage("pgain <record>");

            Console.WriteLine("PInvoke.isigopen");
            var descriptors = ExampleIo.OpenSignalDescriptors(args[0]);
            for (int index = 0; index < descriptors.Length; index++)
                Print(index, descriptors[index].Gain);
            ExampleIo.Close();

            Console.WriteLine("Record.Signals");
            using var record = new Record(args[0]);
            record.Open();
            foreach (var signal in record.Signals)
                Print(signal.Number, signal.Gain);
            return 0;
        }

        private static void Print(int channel, Gain gain) =>
            Console.WriteLine(FormattableString.Invariant($"Signal {channel}: {gain.Value:G}"));
    }
}
