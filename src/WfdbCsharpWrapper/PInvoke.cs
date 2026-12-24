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
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace WfdbCsharpWrapper
{
    public class PInvoke
    {
        internal const string WfdbPath = "wfdb";
        internal static readonly object SignalOutputLock = new();
        internal static SignalFileWriter ManagedSignalOutput { get; private set; }
        internal static object InputSession { get; private set; } = new();
        internal static double? PackedVectorPosition { get; private set; }
        private static bool trackPackedInput;
        private static bool rawSignalOutputOpen;

        // WFDB retains a pushed-back annotation's auxiliary pointer until it reads or closes the stream.
        private static readonly List<(int Annotator, byte[] Buffer)> pushedBackBuffers = new();
        private static bool hasLargeTimeUngetann = true;

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "adumuv")]
        public static extern int adumuv(int s, int a);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "aduphys")]
        public static extern double aduphys(int s, int a);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "anndesc")]
        public static extern IntPtr anndesc(int code);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "annopen")]
        private static extern int AnnOpenNative(string record, [In, Out] Annotator[] aiarray, int nann);

        public static int annopen(string record, Annotator[] aiarray, int nann)
        {
            int status = AnnOpenNative(record, aiarray, nann);
            ResetReplacedAnnotationStreams(record);
            return status;
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "annopen")]
        private static extern int AnnOpenNative(string record, ref Annotator ai, int nann);

        public static int annopen(string record, ref Annotator ai, int nann)
        {
            int status = AnnOpenNative(record, ref ai, nann);
            ResetReplacedAnnotationStreams(record);
            return status;
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "annstr")]
        public static extern IntPtr annstr(int code);




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "calopen")]
        public static extern int calopen(string file);




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "datstr")]
        private static extern IntPtr FormatDateNative(CLong t);

        public static IntPtr datstr(int t) => FormatDateNative(new CLong(t));




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "ecgstr")]
        public static extern IntPtr ecgstr(int code);




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "findsig")]
        public static extern int findsig(string str);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "flushcal")]
        public static extern void flushcal();




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "getafreq")]
        public static extern double getafreq();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "getann")]
        private static extern int GetAnnNative(int an, out NativeAnnotation annot);

        public static int getann(int an, ref Annotation annot)
        {
            int status = GetAnnNative(an, out var native);
            if (status == 0)
            {
                annot = new Annotation(native);
                ReleasePushedBackBuffer(an);
            }

            return status;
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "getbasecount")]
        public static extern double getbasecount();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "getcal")]
        public static extern int getcal(string desc, string units, ref CalibrationInfo cal);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "getcfreq")]
        public static extern double getcfreq();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "getframe")]
        private static extern int GetFrameNative([Out] int[] vector);

        /// <summary>Reads one frame into a buffer sized for the sum of the open input signals' samples per frame.</summary>
        public static int getframe(int[] vector)
        {
            if (!trackPackedInput)
                return GetFrameNative(vector);

            bool resampling = getifreq() != sampfreq(null);
            bool declaredFrame = !resampling && GetNativeTime("i").Value < GetNativeTime("e").Value;
            int status = GetFrameNative(vector);
            if (resampling)
                PackedVectorPosition = null;
            else if (declaredFrame && status > 0)
                PackedVectorPosition += getspf();
            return status;
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "getifreq")]
        public static extern double getifreq();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "getinfo")]
        public static extern IntPtr getinfo(string record);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "getspf")]
        public static extern int getspf();

        /// <summary>Reads one sample per open input signal into a buffer with room for all input signals.</summary>
        public static int getvec(Sample[] vec)
        {
            ArgumentNullException.ThrowIfNull(vec);
            return ReadSampleVector(vec, new int[vec.Length]);
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "getvec")]
        private static extern int GetVectorNative([Out] int[] vector);

        internal static int ReadVector(int[] vector)
        {
            int status = GetVectorNative(vector);
            if (status > 0)
                PackedVectorPosition += 1;
            return status;
        }

        internal static int ReadSampleVector(Sample[] samples, int[] digitalValues)
        {
            int count = ReadVector(digitalValues);
            if (count > 0)
            {
                for (int channel = 0; channel < samples.Length; channel++)
                {
                    // A variable-layout segment can return fewer physical signals than it maps into the vector.
                    if (channel >= count && findsig(channel.ToString(CultureInfo.InvariantCulture)) != channel)
                        break;
                    samples[channel] = new Sample(digitalValues[channel], channel);
                }
            }
            return count;
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "getwfdb")]
        public static extern IntPtr getwfdb();




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "iannclose")]
        private static extern void IAnnCloseNative(int an);

        public static void iannclose(int an)
        {
            IAnnCloseNative(an);
            if (an < 0)
                return;

            ReleasePushedBackBuffer(an);
            // Native annotator numbers are compacted when an input stream closes.
            for (int i = 0; i < pushedBackBuffers.Count; i++)
            {
                var entry = pushedBackBuffers[i];
                if (entry.Annotator > an)
                    pushedBackBuffers[i] = (entry.Annotator - 1, entry.Buffer);
            }
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "iannsettime")]
        private static extern int SeekAnnotationsNative(CLong t);

        public static int iannsettime(int t) => SeekAnnotationsNative(new CLong(t));

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "isgsettime")]
        private static extern int SeekSignalGroupNative(int group, CLong t);

        public static int isgsettime(int sgroup, long t)
        {
            int status = SeekSignalGroupNative(sgroup, ToNativeLong(t));
            if (sgroup == 0)
                TrackPackedSeek(t, status);
            return status;
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "isigopen")]
        private static extern int OpenInputSignalsNative(string record, [In, Out] NativeSignal[] siarray, int nsig);

        public static int isigopen(string record, Signal[] siarray, int nsig)
        {
            var native = ToNativeSignals(siarray);
            int status = OpenInputSignals(record, native, nsig);
            CopyOpenedSignals(siarray, native, nsig, status);
            return status;
        }

        internal static int OpenInputSignals(string record, NativeSignal[] signals, int count)
        {
            ResetInputSession();
            return OpenInputSignalsNative(record, signals, count);
        }

        private static void ResetInputSession()
        {
            InputSession = new();
            trackPackedInput = false;
            PackedVectorPosition = null;
        }

        internal static void TrackPackedInput()
        {
            trackPackedInput = true;
            PackedVectorPosition = 0;
        }

        private static void TrackPackedSeek(long time, int status)
        {
            if (trackPackedInput)
                PackedVectorPosition = status >= 0 ? Math.Abs((double)time) : null;
        }

        private static NativeSignal[] ToNativeSignals(Signal[] signals)
        {
            if (signals == null)
                return null;
            var native = new NativeSignal[signals.Length];
            for (int index = 0; index < signals.Length; index++)
                native[index] = signals[index].ToNative();
            return native;
        }

        private static void CopyOpenedSignals(Signal[] signals, NativeSignal[] native, int requested, int status)
        {
            if (signals == null || status <= 0)
                return;

            int count = (int)Math.Min(signals.Length, Math.Min(Math.Abs((long)requested), status));
            for (int index = 0; index < count; index++)
                signals[index] = Signal.FromNative(native[index]);
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "isigsettime")]
        private static extern int SeekSignalsNative(CLong t);

        public static int isigsettime(long t)
        {
            int status = SeekSignalsNative(ToNativeLong(t));
            TrackPackedSeek(t, status);
            return status;
        }




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mstimstr")]
        private static extern IntPtr FormatMillisecondsNative(CLong t);

        public static IntPtr mstimstr(long t) => FormatMillisecondsNative(ToNativeLong(t));

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "muvadu")]
        public static extern int muvadu(int s, int v);




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "newcal")]
        public static extern int newcal(string file);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "newheader")]
        internal static extern int NewHeaderNative(string record);

        public static int newheader(string record) => UseRawSignalOutput(() => NewHeaderNative(record));




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "oannclose")]
        public static extern void oannclose(int an);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "osigfopen")]
        private static extern int OpenSignalOutputNative([In] NativeSignal[] siarray, int nsig);

        public static int osigfopen(Signal[] siarray, int nsig)
        {
            lock (SignalOutputLock)
            {
                EnsureRawSignalOutputAvailable();
                int status = OpenSignalOutputNative(ToNativeSignals(siarray), nsig);
                rawSignalOutputOpen = status > 0;
                return status;
            }
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "osigopen")]
        private static extern int OpenSignalOutputFromHeaderNative(string record, [In, Out] NativeSignal[] siarray, int nsig);

        public static int osigopen(string record, Signal[] siarray, int nsig)
        {
            lock (SignalOutputLock)
            {
                EnsureRawSignalOutputAvailable();
                var native = ToNativeSignals(siarray);
                int status = OpenSignalOutputFromHeaderNative(record, native, nsig);
                CopyOpenedSignals(siarray, native, nsig, status);
                rawSignalOutputOpen = status > 0 || (rawSignalOutputOpen && record.StartsWith("+", StringComparison.Ordinal));
                return status;
            }
        }




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "physadu")]
        public static extern int physadu(int s, double v);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "putann")]
        private static extern int PutAnnNative(int an, in NativeAnnotation annot);

        public static int putann(int an, ref Annotation annot)
        {
            var native = annot.ToNative(out var buffer);
            int status = PutAnnNative(an, in native);
            GC.KeepAlive(buffer);
            return status;
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "putcal")]
        public static extern int putcal(ref CalibrationInfo cal);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "putinfo")]
        public static extern int putinfo(string info);

        /// <summary>Writes one frame from a buffer sized for the sum of the open output signals' samples per frame.</summary>
        public static int putvec(int[] vector)
        {
            lock (SignalOutputLock)
            {
                EnsureRawSignalOutputAvailable();
                return PutVectorNative(vector);
            }
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "putvec")]
        internal static extern int PutVectorNative([In] int[] vector);

        internal static void EnsureManagedSignalOutputAvailable()
        {
            if (ManagedSignalOutput != null || rawSignalOutputOpen)
                throw new InvalidOperationException("Close the active WFDB signal output before opening another.");
        }

        internal static void OpenManagedSignalOutput(SignalFileWriter owner, NativeSignal[] signals)
        {
            int status = OpenSignalOutputNative(signals, signals.Length);
            if (status == signals.Length)
            {
                ManagedSignalOutput = owner;
                return;
            }

            string error = Wfdb.LastErrorMessage;
            OpenSignalOutputNative(null, 0);
            throw new IOException(error);
        }

        internal static int CloseManagedSignalOutput(SignalFileWriter owner)
        {
            if (!ReferenceEquals(owner, ManagedSignalOutput))
                return 0;

            ManagedSignalOutput = null;
            return OpenSignalOutputNative(null, 0);
        }

        private static void EnsureRawSignalOutputAvailable()
        {
            if (ManagedSignalOutput != null)
                throw new InvalidOperationException("A Record owns the native WFDB signal output.");
        }

        private static int UseRawSignalOutput(Func<int> operation)
        {
            lock (SignalOutputLock)
            {
                EnsureRawSignalOutputAvailable();
                int status = operation();
                rawSignalOutputOpen |= status == 0;
                return status;
            }
        }




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sampfreq")]
        public static extern double sampfreq(string record);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sample")]
        private static extern int ReadSampleNative(int signal, CLong t);

        public static int sample(int s, long t)
        {
            int result = ReadSampleNative(s, ToNativeLong(t));
            if (trackPackedInput)
                PackedVectorPosition = null;
            return result;
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sample_valid")]
        public static extern int sample_valid();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setafreq")]
        public static extern void setafreq(double f);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setanndesc")]
        public static extern int setanndesc(int code, string str);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setannstr")]
        public static extern int setannstr(int code, string str);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setbasecount")]
        public static extern void setbasecount(double count);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setbasetime")]
        public static extern int setbasetime(string time);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setcfreq")]
        public static extern void setcfreq(double freq);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setecgstr")]
        public static extern int setecgstr(int code, string str);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setgvmode")]
        private static extern void SetVectorModeNative(int mode);

        public static void setgvmode(int mode)
        {
            int previousWidth = trackPackedInput ? getspf() : 1;
            SetVectorModeNative(mode);
            if (trackPackedInput && getspf() != previousWidth && PackedVectorPosition != 0)
                PackedVectorPosition = null;
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setheader")]
        private static extern int SetHeaderNative(string record, [In] NativeSignal[] siarray, int nsig);

        public static int setheader(string record, Signal[] siarray, int nsig)
            => UseRawSignalOutput(() => SetHeaderNative(record, ToNativeSignals(siarray), nsig));

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setibsize")]
        public static extern int setibsize(int size);

        public static void setifreq(double f) => SetInputFrequency(f);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setifreq")]
        private static extern int SetInputFrequencyNative(double frequency);

        /// <summary>Sets the input sampling frequency and returns WFDB's status code.</summary>
        public static int SetInputFrequency(double frequency)
        {
            if (!trackPackedInput)
                return SetInputFrequencyNative(frequency);

            double rawFrequency = sampfreq(null);
            double? sourcePosition = getifreq() == rawFrequency
                ? GetPackedVectorPosition(false)
                : null;
            int status = SetInputFrequencyNative(frequency);
            double newFrequency = getifreq();
            if (newFrequency == rawFrequency)
            {
                // WFDB prefetches two values even when asked for the native frequency.
                PackedVectorPosition = status == 0 ? sourcePosition + 2 : null;
            }
            else
                PackedVectorPosition = sourcePosition * (newFrequency / rawFrequency);
            return status;
        }

        internal static double? GetPackedVectorPosition(bool resampling)
        {
            // Native "i" is exact only when one vector is returned per frame and there is no read-ahead.
            if (!resampling && getspf() == 1)
                return (long)GetNativeTime("i").Value;
            return PackedVectorPosition;
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setmsheader")]
        private static extern int SetMultiSegmentHeaderNative(string record, [In, Out] string[] snarray, int nsegments);

        public static int setmsheader(string record, string[] snarray, int nsegments)
            => UseRawSignalOutput(() => SetMultiSegmentHeaderNative(record, snarray, nsegments));

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setobsize")]
        public static extern int setobsize(int size);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setsampfreq")]
        public static extern int setsampfreq(double freq);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "setwfdb")]
        public static extern void setwfdb(string str);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "strann")]
        private static extern int ParseAnnotationCodeNative(string str);

        public static byte strann(string str) => unchecked((byte)ParseAnnotationCodeNative(str));

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "strdat")]
        private static extern CLong ParseDateNative(string str);

        public static int strdat(string str) => checked((int)ParseDateNative(str).Value);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "strecg")]
        private static extern int ParseEcgCodeNative(string code);

        public static byte strecg(string code) => unchecked((byte)ParseEcgCodeNative(code));

        public static int strtim(string str) => unchecked((int)GetNativeTime(str).Value);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "strtim")]
        internal static extern CLong GetNativeTime(string str);

        private static CLong ToNativeLong(long value) => new(checked((nint)value));




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "timstr")]
        private static extern IntPtr FormatTimeNative(CLong t);

        public static IntPtr timstr(long t) => FormatTimeNative(ToNativeLong(t));

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "tnextvec")]
        private static extern CLong NextValidSampleNative(int signal, CLong t);

        public static int tnextvec(int s, long t)
        {
            int status = checked((int)NextValidSampleNative(s, ToNativeLong(t)).Value);
            TrackPackedSeek(status, status);
            return status;
        }




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "ungetann")]
        private static extern int UngetAnnLegacy(int an, in NativeAnnotation annot);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdb_ungetann_LL")]
        private static extern int UngetAnnLargeTime(int an, in LargeTimeAnnotation annot);

        public static int ungetann(int an, ref Annotation annot)
        {
            var native = annot.ToNative(out var buffer);
            if (buffer != null)
                pushedBackBuffers.EnsureCapacity(pushedBackBuffers.Count + 1);

            int status = PushBackAnnotation(an, in native);
            if (status == 0)
            {
                ReleasePushedBackBuffer(an);
                if (buffer != null)
                    pushedBackBuffers.Add((an, buffer));
            }

            GC.KeepAlive(buffer);
            return status;
        }

        private static int PushBackAnnotation(int an, in NativeAnnotation native)
        {
            if (hasLargeTimeUngetann)
            {
                try
                {
                    // The WFDB 10.7.0 legacy shim does not return its status.
                    var annotation = new LargeTimeAnnotation
                    {
                        Time = native.Time.Value,
                        Type = native.Type,
                        SubType = native.SubType,
                        ChannelNumber = native.ChannelNumber,
                        AnnotatorNumber = native.AnnotatorNumber,
                        Aux = native.Aux
                    };
                    return UngetAnnLargeTime(an, in annotation);
                }
                catch (EntryPointNotFoundException)
                {
                    hasLargeTimeUngetann = false;
                }
            }

            return UngetAnnLegacy(an, in native);
        }

        private static void ReleasePushedBackBuffer(int an)
        {
            if (pushedBackBuffers.Count != 0)
                pushedBackBuffers.RemoveAll(entry => entry.Annotator == an);
        }

        private static void ResetReplacedAnnotationStreams(string record)
        {
            if (!record.StartsWith("+", StringComparison.Ordinal))
                ResetAnnotationStreams();
        }

        private static void ResetAnnotationStreams()
        {
            pushedBackBuffers.Clear();
            Annotator.ResetOpenAnnotators();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LargeTimeAnnotation
        {
            internal long Time;
            internal byte Type;
            internal byte SubType;
            internal byte ChannelNumber;
            internal byte AnnotatorNumber;
            internal IntPtr Aux;
        }




        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdb_ammap")]
        private static extern int MapAhaCodeNative(int c);

        public static byte wfdb_ammap(int c) => unchecked((byte)MapAhaCodeNative(c));

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdb_annpos")]
        public static extern int wfdb_annpos(int c);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdb_isann")]
        private static extern int IsAnnotationCodeNative(int c);

        public static bool wfdb_isann(int c) => IsAnnotationCodeNative(c) != 0;

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdb_isqrs")]
        private static extern int IsQrsNative(int c);

        public static bool wfdb_isqrs(int c) => IsQrsNative(c) != 0;

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdb_mamap")]
        public static extern int wfdb_mamap(int c, int s);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdb_map1")]
        private static extern int Map1Native(int c);

        public static byte wfdb_map1(int c) => unchecked((byte)Map1Native(c));

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdb_map2")]
        private static extern int Map2Native(int c);

        public static byte wfdb_map2(int c) => unchecked((byte)Map2Native(c));

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdb_setannpos")]
        public static extern int wfdb_setannpos(int c, int p);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdb_setisqrs")]
        private static extern int SetIsQrsNative(int c, int isQrs);

        public static bool wfdb_setisqrs(int c, int isQrs) => SetIsQrsNative(c, isQrs) != 0;

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdb_setmap1")]
        public static extern int wfdb_setmap1(int c, int c2);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdb_setmap2")]
        public static extern int wfdb_setmap2(int c, int c2);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbcflags")]
        public static extern IntPtr wfdbcflags();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbdefwfdb")]
        public static extern IntPtr wfdbdefwfdb();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbdefwfdbcal")]
        public static extern IntPtr wfdbdefwfdbcal();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdberror")]
        public static extern IntPtr wfdberror();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbfile")]
        public static extern IntPtr wfdbfile(string type, string record);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbflush")]
        public static extern void wfdbflush();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbgetskew")]
        public static extern int wfdbgetskew(int s);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbgetstart")]
        private static extern CLong GetSignalStartNative(int signal);

        public static int wfdbgetstart(int s) => checked((int)GetSignalStartNative(s).Value);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbinit")]
        private static extern int WfdbInitNative(string record, [In, Out] Annotator[] aiarray, int nann, [In, Out] NativeSignal[] siarray, int nsig);

        public static int wfdbinit(string record, Annotator[] aiarray, int nann, Signal[] siarray, int nsig)
        {
            var native = ToNativeSignals(siarray);
            ResetInputSession();
            int status = WfdbInitNative(record, aiarray, nann, native, nsig);
            CopyOpenedSignals(siarray, native, nsig, status);
            ResetReplacedAnnotationStreams(record);
            return status;
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbldflags")]
        public static extern IntPtr wfdbldflags();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbmemerr")]
        public static extern void wfdbmemerr(int exitOnError);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbputprolog")]
        private static extern int WriteSignalPrologNative(string prolog, CLong bytes, int signal);

        public static long wfdbputprolog(string prolog, long bytes, int s) => WriteSignalPrologNative(prolog, ToNativeLong(bytes), s);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbquiet")]
        public static extern void wfdbquiet();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbquit")]
        private static extern void WfdbQuitNative();

        public static void wfdbquit()
        {
            lock (SignalOutputLock)
            {
                ResetInputSession();
                WfdbQuitNative();
                ManagedSignalOutput = null;
                rawSignalOutputOpen = false;
                ResetAnnotationStreams();
            }
        }

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbsetiskew")]
        public static extern void wfdbsetiskew(int s, int skew);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbsetskew")]
        public static extern void wfdbsetskew(int s, int skew);

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbsetstart")]
        private static extern void SetSignalStartNative(int signal, CLong bytes);

        public static void wfdbsetstart(int s, long bytes) => SetSignalStartNative(s, ToNativeLong(bytes));

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbverbose")]
        public static extern void wfdbverbose();

        [DllImport(WfdbPath, CallingConvention = CallingConvention.Cdecl, EntryPoint = "wfdbversion")]
        public static extern IntPtr wfdbversion();

    }
}
