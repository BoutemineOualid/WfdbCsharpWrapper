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
using System.Linq;

namespace WfdbCsharpWrapper.Examples
{
    internal static class PSamples
    {
        internal static int Run(string[] args)
        {
            if (args.Length is < 1 or > 2)
                return ExampleIo.Usage("psamples <record> [count]");

            int count = args.Length == 2 ? ExampleIo.ParseSampleCount(args[1]) : 10;
            using var record = new Record(args[0]);
            record.Open();
            Console.WriteLine(FormattableString.Invariant($"Record {record.Name} at {record.SamplingFrequency.Value:G} Hz"));
            var signals = record.Signals.ToArray();
            foreach (var signal in signals)
                Console.WriteLine($"Signal {signal.Number}: {signal.Description} ({signal.Units ?? "mV"})");

            Console.WriteLine("Sample\tSignal\tADU\tPhysical value\tMicrovolts");
            int index = 0;
            foreach (var vector in record.GetSamples(count))
            {
                foreach (var sample in vector)
                {
                    int channel = sample.SignalNumber;
                    bool missing = sample.Adu == Sample.InvalidSampleAduValue || channel < 0;
                    string physical = missing ? "missing" : FormattableString.Invariant($"{sample.ToPhys():G6}");
                    string microvolts = missing ? "missing" : (signals[channel].Units ?? "mV") == "mV"
                        ? FormattableString.Invariant($"{sample.ToMicrovolts()}") : "n/a";
                    Console.WriteLine($"{index}\t{channel}\t{sample.Adu}\t{physical}\t{microvolts}");
                }
                index++;
            }
            return 0;
        }
    }
}
