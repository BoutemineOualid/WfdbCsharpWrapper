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
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace WfdbCsharpWrapper
{
    /// <summary>
    /// Holds the name and global attributes of a given signal.
    /// </summary>
    public struct Signal : IComparable<Signal>, IEquatable<Signal>, IEnumerable<Sample>, IDisposable
    {
        private NativeSignal native;
        private InputChannel channel;

        private sealed class InputChannel(Record record, int number)
        {
            internal Record Record { get; set; } = record;
            internal int Number { get; } = number;
            internal object Session { get; } = PInvoke.InputSession;
            internal Time CurrentTime { get; set; }
        }

        #region Signal metadata
        /// <summary>
        /// Name of the file in which samples of the associated signal are stored.
        /// <remarks>
        /// Input signal files are found by prefixing FileName with
        /// each of the components of the database path in turn.
        /// FileName may include relative or absolute path specifications
        /// if necessary; the use of an absolute pathname, combined with an initial null
        /// component in WFDB, reduces the time needed to find the signal file to a minimum.
        /// If FileName is ‘-’, it refers to the standard input or output.
        /// </remarks>
        /// </summary>
        public String FileName
        {
            get { return Marshal.PtrToStringAnsi(native.FileName); }
            set { native.FileName = Marshal.StringToHGlobalAnsi(value); }
        }

        /// <summary>
        /// Signal's description text.
        /// <remarks>
        /// This is a string without embedded newlines (e.g., ‘ECG lead V1’ or ‘trans-thoracic impedance’). 
        /// The length of the description string is restricted to a maximum of <see cref="MaxDescriptionLength"/> characters,
        /// not including the null.
        /// </remarks>
        /// </summary>
        public string Description
        {
            get { return Marshal.PtrToStringAnsi(native.Description); }
            set
            {
                if (value != null && value.Length > MaxDescriptionLength)
                    throw new ArgumentOutOfRangeException(paramName: "value", message: string.Format(
                                                              "The length of description should not exceed {0} characters.",
                                                              MaxDescriptionLength));

                native.Description = Marshal.StringToHGlobalAnsi(value);
            }
        }

        /// <summary>
        /// Specifies the physical units of the signal; if null, the units are assumed to
        /// be millivolts (mV unless otherwise specified).
        /// <remarks>
        /// The length of the units string is restricted to a maximum of
        /// <see cref="MaxUnitsLength"/> characters (not including the null).
        /// </remarks>
        /// </summary>
        public string Units
        {
            get { return Marshal.PtrToStringAnsi(native.Units); }
            set
            {
                if (value != null && value.Length > MaxUnitsLength)
                    throw new ArgumentOutOfRangeException("Value",
                                                          string.Format(
                                                              "The length of units should not exceed {0} characters.",
                                                              MaxUnitsLength));

                native.Units = Marshal.StringToHGlobalAnsi(value);
            }
        }

        /// <summary>
        /// The number of analog-to-digital converter units (adus) per physical unit (<see cref="Units"/>)
        /// relative to the original analog signal; for an ECG, this is roughly
        /// equal to the amplitude of a normal QRS complex. If gain is zero, no amplitude
        /// calibration is available; in this case, a gain of <see cref="WfdbCsharpWrapper.Gain.DefaultGain"/>
        /// may be assumed.
        /// </summary>
        public Gain Gain
        {
            get { return native.Gain; }
            set { native.Gain = value; }
        }

        /// <summary>
        /// The initial value of the associated signal (i.e., the value of sample number 0).
        /// </summary>
        public Sample InitValue
        {
            get { return native.InitialValue; }
            set { native.InitialValue = value; }
        }

        /// <summary>
        /// The signal group number. All signals in a given group are stored in the same file.
        /// If there are two or more signals in a group, the file is called a multiplexed signal
        /// file. Group numbers begin at 0; arrays of Signal are always
        /// kept ordered with respect to the group number, so that signals belonging to the
        /// same group are described by consecutive entries in the array.
        /// </summary>
        public Group Group
        {
            get { return native.Group; }
            set { native.Group = value; }
        }

        /// <summary>
        /// The signal storage format. 
        /// <remarks>
        /// The most commonly-used formats are format 8 (8-bit
        /// first differences), format 16 (16-bit amplitudes), and format 212 (pairs of 12-bit
        /// amplitudes bit-packed into byte triplets). See <see cref="SignalStorageFormat"/> enumeration for a complete
        /// list of supported formats.
        /// All signals belonging to the same group must be
        /// stored in the same format.
        /// </remarks>
        /// </summary>
        public SignalStorageFormat Format
        {
            get { return native.Format; }
            set { native.Format = value; }
        }

        /// <summary>
        /// The number of samples per frame. This is 1, for all except oversampled signals
        /// in multi-frequency records, for which spf may be any positive integer.
        /// <remarks>
        /// Note that non-integer values are not permitted (thus the frame rate must be chosen
        /// such that all sampling frequencies used in the record are integer multiples of
        /// the frame rate).
        /// </remarks>
        /// </summary>
        public int SamplesPerFrame
        {
            get { return native.SamplesPerFrame; }
            set { native.SamplesPerFrame = value; }
        }

        /// <summary>
        /// The block size, in bytes.
        /// <remarks>
        /// For signal files that reside on Unix character device
        /// special files (or their equivalents), the BlockSize field indicates how many bytes
        /// must be read or written at a time. For ordinary disk files, BlockSize is zero. 
        /// All signals belonging to a given group have the same BlockSize.
        /// </remarks>
        /// </summary>
        public int BlockSize
        {
            get { return native.BlockSize; }
            set { native.BlockSize = value; }
        }

        /// <summary>
        /// The ADC resolution in bits.
        /// <remarks>
        /// Typical ADCs have resolutions between 8 and 16
        /// bits inclusive.
        /// </remarks>
        /// </summary>
        public int AdcResolution
        {
            get { return native.AdcResolution; }
            set { native.AdcResolution = value; }
        }

        /// <summary>
        /// The ADC output given an input that falls exactly at the center of the ADC
        /// range (normally 0 VDC).
        /// <remarks>
        /// Bipolar ADCs produce two’s complement output; for
        /// these, AdcZero is usually zero. For the MIT DB, however, an offset binary
        /// ADC was used, and AdcZero was 1024.
        /// </remarks>
        /// </summary>
        public int AdcZero
        {
            get { return native.AdcZero; }
            set { native.AdcZero = value; }
        }

        /// <summary>
        /// The value of ADC output that would map to 0 physical units input.
        /// <remarks>
        /// The value of AdcZero is not synonymous with that of Baseline (the isoelectric or physical
        /// zero level of the signal); the Baseline is a characteristic of the signal, while
        /// AdcZero is a characteristic of the digitizer. The value of baseline need not
        /// necessarily lie within the output range of the ADC; for example, if the units
        /// are ‘degrees_Kelvin’, and the ADC range is 200–300 degrees Kelvin, baseline
        /// corresponds to absolute zero, and lies well outside the range of values actually
        /// produced by the ADC.
        /// </remarks>
        /// </summary>
        public int Baseline
        {
            get { return native.Baseline; }
            set { native.Baseline = value; }
        }

        /// <summary>
        /// The number of samples in the signal. (Exception: in multi-frequency records,
        /// NumberOfSamples is the number of samples divided by SamplesPerFrame, see above, i.e., the number of
        /// frames.).
        /// <remarks>
        /// All signals in a given record must have the same NumberOfSamples. If NumberOfSamples is
        /// zero, the number of samples is unspecified, and the cksum 
        /// is not used; this is useful for specifying signals that are obtained from pipes,
        /// for which the length may not be known.
        /// </remarks>
        /// </summary>
        public int NumberOfSamples
        {
            get { return checked((int)native.NumberOfSamples.Value); }
            set { native.NumberOfSamples = new CLong(value); }
        }

        /// <summary>
        /// A 16-bit checksum of all samples. This field is not usually accessed by application
        /// programs; newheader records checksums calculated by <see cref="PInvoke.putvec"/> when it creates a
        /// new ‘hea’ file, and getvec compares checksums that it calculates against cksum
        /// at the end of the record, provided that the entire record was read through
        /// without skipping samples.
        /// </summary>
        public int CheckSum
        {
            get { return native.CheckSum; }
            set { native.CheckSum = value; }
        }

        #endregion

        #region Properties
        /// <summary>
        /// Gets the signal number.
        /// </summary>
        /// <remarks>
        /// Signals opened by the managed record API keep their zero-based channel index.
        /// Descriptors returned by low-level calls can resolve their number through the current native session.
        /// </remarks>
        public int Number
        {
            get { return channel?.Number ?? (native.FileName == IntPtr.Zero ? -1 : PInvoke.findsig(Description)); }
        }

        /// <summary>
        /// Gets the record to which this signal belongs.
        /// </summary>
        public Record Record
        {
            get { return channel?.Record; }
        }

        /// <summary>
        /// Gets or sets the intersignal's skew.
        /// </summary>
        public int Skew
        {
            get { return PInvoke.wfdbgetskew((int)this.Number); }
            set { PInvoke.wfdbsetskew((int)this.Number, value); }
        }

        /// <summary>
        /// Returns the current reading pointer's position.
        /// </summary>
        public Time CurrentTime
        {
            get { return channel?.CurrentTime ?? Time.Zero; }
        }

        #endregion

        #region Indexer

        public Sample this[Time t]
        {
            get { return this.ReadNext(t); }
        }

        public bool IsEof
        {
            get
            {
                EnsureReadable();
                if (Record?.GetPackedEndPosition() is long end)
                    return (int)CurrentTime >= end;
                return this.CurrentTime == this.Duration;
            }
        }

        public Time Duration
        {
            get
            {
                return (int)this.NumberOfSamples;
            }
        }

        #endregion

        #region Methods
        /// <summary>
        /// Moves the reading pointer to the specified position.
        /// </summary>
        /// <remarks>
        /// WFDB lib implements a single global pointer for all available signals in the current record at the same time.
        /// The current wrapper implementation however uses a backing field to keep track of the last position for each signal independently.
        /// This helps when reading data from each signal independently by keeping the state of the record's pointer for each signal independently.
        /// Although it allows the calling code to manipulate each signal's data in isolation, the current implementation will only work in a singlethreaded context.
        /// Concurrent access might result in an unpredictable behaviour.
        /// </remarks>
        /// <param name="t">The new pointer position.</param>
        public void Seek(Time t)
        {
            EnsureReadable();
            if (Record?.GetPackedEndPosition() is long end)
            {
                long position = Math.Abs((long)(int)t);
                // tnextvec scans for the next nonmissing value and can land on packed padding.
                bool alreadyAtPosition = PInvoke.getifreq() != PInvoke.sampfreq(null) &&
                    PInvoke.PackedVectorPosition == position;
                if (position >= end || position > int.MaxValue ||
                    (!alreadyAtPosition && PInvoke.isigsettime(position) < 0))
                    throw new InvalidOperationException("EOF reached or improper seek.");

                channel.CurrentTime = (int)position;
                return;
            }

            var ret = PInvoke.tnextvec((int)this.Number, t);
            if (ret == -1)
                throw new InvalidOperationException("EOF reached or improper seek.");

            channel.CurrentTime = t;
        }

        internal void EnsureReadable()
        {
            if (channel?.Record is null || !ReferenceEquals(channel.Session, PInvoke.InputSession))
                throw new InvalidOperationException("Open the record before reading its signals.");
        }

        /// <summary>
        /// Returns the available sample at the specified position.
        /// </summary>
        /// <param name="t">Position of the sample to be read.</param>
        /// <returns>The available sample at the specified position.</returns>
        public Sample ReadNext(Time t)
        {
            this.Seek(t);
            var digitalValues = new int[this.Record.signals.Count];
            var ret = PInvoke.ReadVector(digitalValues);
            if (ret == -1) // EoF
                throw new InvalidOperationException("Failure : EOF reached");
            if (ret == -3)
                throw new NotSupportedException("Unexpected physical end of file.");
            if (ret == -4)
                throw new NotSupportedException("Checksum error.");
            int channel = this.Number;
            this.channel.CurrentTime += 1;
            return new Sample(digitalValues[channel], channel);
        }


        /// <summary>
        /// Returns the specified number of samples starting from the specified position.
        /// </summary>
        /// <param name="from">Reading position.</param>
        /// <param name="count">Number of samples to be read.</param>
        /// <returns>A list containing the available samples starting for the specified position.</returns>
        public IEnumerable<Sample> ReadNext(Time from, int count)
        {
            EnsureReadable();
            List<Sample> samples;
            
            try
            {
                Seek(from);
            }
            catch (Exception e)
            {
                throw new ArgumentException(e.Message, "from");
            }

            ValidatePackedReadCount(count);
            try
            {
                samples = new List<Sample>(Sample.GetSamples(this, count));
            }
            catch (Exception e)
            {
                throw new ArgumentException(e.Message, "count");
            }

            if (samples.Count < count)
            {
                samples.Clear();
                throw new ArgumentOutOfRangeException("count", "The number of remaining samples is less than the specified number");
            }

            channel.CurrentTime += count;
            return samples;
        }


        /// <summary>
        /// Returns the Sample at the next pointer location.
        /// </summary>
        /// <returns>Sample at the next pointer location.</returns>
        public Sample ReadNext()
        {
            return ReadNext(CurrentTime);
        }

        /// <summary>
        /// Returns a list containing the specified number of samples available starting from the current pointer location.
        /// </summary>
        /// <param name="count">Number of samples you want to read.</param>
        /// <returns>A list containing the available samples starting for the current pointer location.</returns>
        public IEnumerable<Sample> ReadNext(int count)
        {
            if (IsEof)
                throw new InvalidOperationException("Failure : EOF reached");
            if (count<0)
                throw new ArgumentOutOfRangeException("count", "Please specify a positive value.");
            
            // moving the pointer to the last known position.
            // The current wrapper implementation however uses a backing field to keep track of the last position for each signal independently.
            // This helps when reading data from each signal independently by keeping the state of the record's pointer for each signal independently.
            // Although it allows the calling code to manipulate each signal's data in isolation, the current implementation will only work in a singlethreaded context.
            // Concurrent access might result in an unpredictable behaviour.
            this.Seek(this.CurrentTime);
            ValidatePackedReadCount(count);
            var samples = new List<Sample>(Sample.GetSamples(this, count));

            if (samples.Count < count)
            {
                samples.Clear();
                throw new ArgumentOutOfRangeException("count", "the number of remaining samples is less than the specified number");
            }
            
            channel.CurrentTime += count;
            return samples;
        }

        private void ValidatePackedReadCount(int count)
        {
            if (Record?.GetPackedEndPosition() is long end && count > end - (int)CurrentTime)
                throw new ArgumentOutOfRangeException(nameof(count), "The number of remaining samples is less than the specified number");
        }

        /// <summary>
        /// Returns the available samples from the current position to the end of the signal.
        /// </summary>
        /// <returns></returns>
        public IEnumerable<Sample> ReadToEnd()
        {
            while (!this.IsEof)
            {
                yield return this.ReadNext();
            }
        }

        /// <summary>
        /// Enumerates all available samples in the current signal from the beginning.
        /// </summary>
        /// <remarks>The first move of each enumerator resets the signal's read position.</remarks>
        /// <returns>A sequence containing all available samples.</returns>
        public IEnumerable<Sample> ReadAll()
        {
            this.Seek(0);
            foreach (var sample in ReadToEnd())
                yield return sample;
        }

        /// <summary>
        /// Gets the available signals in the specified record.
        /// </summary>
        /// <param name="record">The name of the record to be opened.</param>
        /// <returns>A list containing the signals of the specified record.</returns>
        public static IEnumerable<Signal> GetSignals(string record)
        {
            var owner = new Record(record);
            var signals = GetSignals(owner);
            owner.signals.AddRange(signals);
            return signals;
        }

        /// <summary>
        /// Returns a list containing the available signals in the specified record.
        /// </summary>
        /// <param name="record">Record to be read.</param>
        /// <returns>List of available signals in the specified record.</returns>
        internal static List<Signal> GetSignals(Record record)
        {
            // Managed reads allocate buffers for the channels owned by one record.
            if (record.Name?.StartsWith("+", StringComparison.Ordinal) == true)
                throw new ArgumentException("Use PInvoke.isigopen to append input signals.", nameof(record));

            int signalCount = GetSignalsCount(record);
            var nativeSignals = new NativeSignal[signalCount];
            int opened = PInvoke.OpenInputSignals(record, nativeSignals, nativeSignals.Length);
            if (opened < 0)
                throw new IOException(Wfdb.LastErrorMessage);

            var signals = new List<Signal>(opened);
            for (int index = 0; index < opened; index++)
                signals.Add(new Signal { native = nativeSignals[index], channel = new InputChannel(record, index) });
            if (signals.Exists(signal => signal.Format is SignalStorageFormat.Sf310Bit or SignalStorageFormat.Sf311Bit))
                PInvoke.TrackPackedInput();
            return signals;
        }

        /// <summary>
        /// Gets the number of available signals in the specified record.
        /// </summary>
        /// <param name="record">The name of the record to be read.</param>
        /// <returns>The number of available signals.</returns>
        public static int GetSignalsCount(string record)
        {
            if (string.IsNullOrEmpty(record))
                throw new ArgumentNullException(nameof(record), "A record name is required.");

            int signalsCount = PInvoke.isigopen(record, null, 0);

            if (signalsCount == -1) // no input file
                throw new ArgumentNullException("record", "The specified input file does not exist.");
            else if (signalsCount == -2)
                throw new ArgumentException("Invalid header file.", "record");
            return signalsCount;
        }

        internal void SetCurrentTime(Time time)
        {
            channel.CurrentTime = time;
        }

        #endregion

        #region Overriden Methods
        public int CompareTo(Signal other)
        {
            return this.Description.CompareTo(other.Description);
        }

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(null, obj)) return false;
            if (obj.GetType() != typeof(Signal)) return false;
            return Equals((Signal)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int result = native.FileName.GetHashCode();
                result = (result * 397) ^ native.Description.GetHashCode();
                result = (result * 397) ^ native.SamplesPerFrame;
                result = (result * 397) ^ native.NumberOfSamples.GetHashCode();
                return result;
            }
        }

        public void Dispose()
        {
            if (channel != null)
            {
                channel.Record = null;
                channel.CurrentTime = Time.Zero;
            }
        }

        public override string ToString()
        {
            var result = string.Format("Signal {0}, {1}, {2} samples, {3}", this.Number, this.Description, this.NumberOfSamples, this.Format);
            return result;
        }

        public bool Equals(Signal other)
        {
            return other.native.FileName.Equals(native.FileName) && other.native.Description.Equals(native.Description) && other.native.SamplesPerFrame == native.SamplesPerFrame && other.native.NumberOfSamples.Equals(native.NumberOfSamples);
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return this.ReadAll().GetEnumerator();
        }

        public IEnumerator<Sample> GetEnumerator()
        {
            return this.ReadAll().GetEnumerator();
        }

        #endregion

        internal Signal AsOutputDefinition(int defaultAdcResolution)
        {
            var definition = this;
            // Output channels describe the layout without pointing to a native input stream.
            definition.native.FileName = IntPtr.Zero;
            definition.channel = null;
            definition.SamplesPerFrame = Math.Max(1, definition.SamplesPerFrame);
            definition.BlockSize = 0;
            definition.InitValue = 0;
            definition.NumberOfSamples = 0;
            definition.CheckSum = 0;
            if (definition.AdcResolution == 0)
                definition.AdcResolution = defaultAdcResolution;
            return definition;
        }

        internal NativeSignal ToNative() => native;

        internal static Signal FromNative(NativeSignal info) => new Signal { native = info };

        internal NativeSignal WithNativeOutputNames(IntPtr dataFileName, IntPtr channelDescription)
        {
            var definition = native;
            definition.FileName = dataFileName;
            definition.Description = channelDescription;
            return definition;
        }

        #region Operators overloads
        public static bool operator ==(Signal value1, Signal value2)
        {
            return value1.Equals(value2);
        }

        public static bool operator !=(Signal value1, Signal value2)
        {
            return !value1.Equals(value2);
        }

        public static bool operator >(Signal value1, Signal value2)
        {
            return value1.Number > value2.Number;
        }

        public static bool operator <(Signal value1, Signal value2)
        {
            return value1.Number < value2.Number;
        }

        public static implicit operator int (Signal value)
        {
            return value.Number;
        }

        #endregion

        #region Consts

        /// <summary>
        /// Maximum allowed characters length of <see cref="Description"/>
        /// </summary>
        public const int MaxDescriptionLength = 60;

        /// <summary>
        /// Maximum allowed characters length of <see cref="Units"/>
        /// </summary>
        public const int MaxUnitsLength = 20;

        #endregion

    }

    // The field order and sizes match WFDB_Siginfo. Only this type crosses the ABI.
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeSignal
    {
        internal IntPtr FileName;
        internal IntPtr Description;
        internal IntPtr Units;
        internal double Gain;
        internal int InitialValue;
        internal int Group;
        internal SignalStorageFormat Format;
        internal int SamplesPerFrame;
        internal int BlockSize;
        internal int AdcResolution;
        internal int AdcZero;
        internal int Baseline;
        internal CLong NumberOfSamples;
        internal int CheckSum;
    }
}
