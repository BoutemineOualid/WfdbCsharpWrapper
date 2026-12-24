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
    /// 
    /// </summary>
    public class Record : IEnumerable<Signal>, IComparable<Record>, IEquatable<Record>, IDisposable
    {
        private readonly SignalFileWriter output;
        private Frequency samplingFrequency;

        public Record(string name)
        {
            this.IsNew = true;
            this.Name = name;
        }

        private Record(string name, Frequency samplingFrequency) : this(name)
        {
            ValidateOutputFrequency(samplingFrequency);
            output = new SignalFileWriter(name);
            this.samplingFrequency = samplingFrequency;
        }

        /// <summary>Creates a record to configure and write at the specified path without an extension.</summary>
        /// <remarks>Specify a positive sampling frequency. The output files are published by <see cref="Save"/>.</remarks>
        public static Record Create(string name, Frequency samplingFrequency)
        {
            return new Record(name, samplingFrequency);
        }

        /// <summary>Creates a destination with the channel metadata and sampling frequency of this open input record.</summary>
        /// <param name="name">A different destination path without an extension.</param>
        /// <param name="format">A format override. Omitting it preserves the input formats.</param>
        /// <remarks>Use <see cref="GetFrames"/> to copy the native frame layout, including oversampled channels.</remarks>
        public Record CreateOutput(string name, SignalStorageFormat? format = null)
        {
            EnsureInput();
            if (IsNew)
                throw new InvalidOperationException("Open the source record before creating a copy.");

            var destination = Create(name, SamplingFrequency);
            foreach (var signal in signals)
            {
                var definition = signal;
                if (format.HasValue)
                    definition.Format = format.Value;
                destination.AddSignal(definition);
            }
            return destination;
        }

        #region Properties

        private string name = string.Empty;
        /// <summary>
        /// Gets the name of the record.
        /// </summary>
        /// <remarks>
        /// You may qualify the name with the full/relative path on the hard disk. 
        /// </remarks>
        public string Name
        {
            get
            {
                return name;
            }
            private set
            {
                name = value;
            }
        }

        private static object syncLock = new object();
        /// <summary>
        /// Gets the signals available in this record.
        /// You should call <seealso cref="Open"/> before using this member.
        /// </summary>
        internal List<Signal> signals = new List<Signal>();
        /// <summary>
        /// Gets the signals associated with this record.
        /// </summary>
        public IEnumerable<Signal> Signals
        {
            get
            {
                return output == null ? signals : signals.AsReadOnly();
            }
        }

        private string info = string.Empty;
        /// <summary>
        /// Gets or sets the info associated with this record.
        /// </summary>
        public string Info
        {
            get { return info; }
            set { info = value; }
        }

        /// <summary>
        /// Gets a Boolean value indicating whether this record is new or not.
        /// </summary>
        public bool IsNew { get; private set; }

        /// <summary>
        /// Gets or sets the record frame rate in Hz.
        /// </summary>
        public Frequency SamplingFrequency
        {
            get { return samplingFrequency; }
            set
            {
                if (output != null)
                {
                    output.EnsureConfigurable();
                    ValidateOutputFrequency(value);
                }
                samplingFrequency = value;
            }
        }
        #endregion

        #region Indexer
        /// <summary>
        /// Returns the signal at the specified index.
        /// </summary>
        /// <param name="i">Signal's index</param>
        /// <returns>Signal object at the specified index.</returns>
        public Signal this[int i]
        {
            get
            {
                if (i >= this.signals.Count)
                    throw new ArgumentOutOfRangeException("i");
                return this.signals[i];
            }
        }
        #endregion

        #region Methods
        /// <summary>Adds an uncalibrated format 16 channel to the current group.</summary>
        public void AddSignal()
        {
            AddSignal(SignalStorageFormat.Sf16Bit);
        }

        /// <summary>Adds an uncalibrated channel in the specified format to the current group.</summary>
        public void AddSignal(SignalStorageFormat format)
        {
            AddSignal(format, signals.Count == 0 ? (Group)0 : signals[^1].Group);
        }

        /// <summary>Adds an uncalibrated channel to the current group or starts the next group.</summary>
        public void AddSignal(SignalStorageFormat format, Group group)
        {
            AddSignal(new Signal { Format = format, Group = group });
        }

        /// <summary>Adds a channel to the output layout using the supplied signal metadata.</summary>
        /// <remarks>Groups start at zero and occupy consecutive channels. Each group uses one file and one format.</remarks>
        public void AddSignal(Signal signal)
        {
            GetOutput().EnsureConfigurable();
            var format = SignalFileWriter.GetFormatInfo(signal.Format);
            int group = signal.Group;
            int previousGroup = signals.Count == 0 ? -1 : (int)signals[^1].Group;
            if (group < 0 || group < previousGroup || group > previousGroup + 1)
                throw new ArgumentException("Add channels in consecutive groups starting at zero.", nameof(signal));
            if (group == previousGroup && signals[^1].Format != signal.Format)
                throw new NotSupportedException("All channels in the same signal group must use the same format.");
            if (signal.SamplesPerFrame < 0)
                throw new ArgumentOutOfRangeException(nameof(signal), "Samples per frame cannot be negative.");
            SignalFileWriter.ValidateMetadata(signal);
            signals.Add(signal.AsOutputDefinition(format.Resolution));
        }

        /// <summary>Removes the channel at the given index before writing the first frame.</summary>
        public void RemoveSignal(int index)
        {
            GetOutput().EnsureConfigurable();
            int group = signals[index].Group;
            signals.RemoveAt(index);
            if ((index > 0 && (int)signals[index - 1].Group == group) ||
                (index < signals.Count && (int)signals[index].Group == group))
                return;

            for (int channel = index; channel < signals.Count; channel++)
            {
                var signal = signals[channel];
                signal.Group = (int)signal.Group - 1;
                signals[channel] = signal;
            }
        }

        /// <summary>Writes a frame with each channel's samples together, in channel order.</summary>
        /// <remarks>Use one producer per output record. The first frame freezes the layout and sampling frequency.
        /// Use <see cref="Sample.InvalidSampleAduValue"/> for a missing sample in formats with a missing-sample marker.
        /// Format 8 requires differences between successive samples on a channel to be between -128 and 127.</remarks>
        public void WriteFrame(ReadOnlySpan<int> samples)
        {
            GetOutput().WriteFrame(samples, signals);
        }

        /// <summary>Finishes writing and publishes the output data and header files.</summary>
        public void Save()
        {
            GetOutput().Save(samplingFrequency.Value);
            IsNew = false;
        }

        private SignalFileWriter GetOutput()
        {
            return output ?? throw new InvalidOperationException("Use Record.Create to open an output record.");
        }

        private void EnsureInput()
        {
            if (output != null)
                throw new InvalidOperationException("Save the output record and open a separate input record to read its samples.");
        }

        private static void ValidateOutputFrequency(Frequency frequency)
        {
            if (!double.IsFinite(frequency.Value) || frequency.Value <= 0)
                throw new ArgumentOutOfRangeException(nameof(frequency), "Specify a finite, positive sampling frequency.");
        }

        /// <summary>
        /// Returns the specified number of available samples from the available signals at the same time.
        /// </summary>
        /// <param name="numberOfSamples">Number of samples to be returned</param>
        /// <returns>A list of sample vectors where each entry holds the a vector containing the samples available at the current pointer in each signal.</returns>
        public List<Sample[]> GetSamples(int numberOfSamples)
        {
            EnsureInput();
            if (numberOfSamples > 0 && GetPackedLastVectorTime() is double last)
            {
                bool resampling = PInvoke.getifreq() != PInvoke.sampfreq(null);
                double position = PInvoke.GetPackedVectorPosition(resampling)
                    ?? throw new InvalidOperationException("Seek before reading vectors after changing the native input position or mode.");
                numberOfSamples = (int)Math.Min(numberOfSamples, Math.Max(0, Math.Floor(Math.BitIncrement(last - position)) + 1));
            }
            return new List<Sample[]>(Sample.GetSamples(numberOfSamples, this.signals.Count));
        }

        /// <summary>Reads up to the requested number of native frames from the current input position.</summary>
        /// <remarks>Each frame contains each channel's full set of samples in channel order.</remarks>
        public List<int[]> GetFrames(int numberOfFrames)
        {
            EnsureInput();
            if (IsNew)
                throw new InvalidOperationException("Open the input record before reading frames.");
            ArgumentOutOfRangeException.ThrowIfNegative(numberOfFrames);

            int width = GetFrameWidth(signals);
            numberOfFrames = LimitPackedFrames(numberOfFrames);
            var frames = new List<int[]>();
            while (frames.Count < numberOfFrames)
            {
                var frame = new int[width];
                int status = PInvoke.getframe(frame);
                if (status == -1)
                    break;
                if (status <= 0)
                    throw new IOException(Wfdb.LastErrorMessage);
                frames.Add(frame);
            }
            return frames;
        }

        private int LimitPackedFrames(int requested)
        {
            if (requested <= 0 || PInvoke.getifreq() != PInvoke.sampfreq(null) || GetPackedSourceLength() is not long end)
                return requested;

            int samplesPerFrame = PInvoke.getspf();
            long position = (long)PInvoke.GetNativeTime("i").Value;
            return position >= 0
                ? (int)Math.Min(requested, Math.Max(0, (end - position) / samplesPerFrame))
                : requested;
        }

        internal long? GetPackedEndPosition()
        {
            return GetPackedLastVectorTime() is double last ? checked((long)Math.Floor(Math.BitIncrement(last)) + 1) : null;
        }

        private double? GetPackedLastVectorTime()
        {
            if (GetPackedSourceLength() is not long samples)
                return null;

            double frequency = PInvoke.sampfreq(null);
            if (frequency <= 0)
                return null;

            // Returning a vector past the final input timestamp can interpolate using packed padding.
            return (samples - 1) * (PInvoke.getifreq() / frequency);
        }

        private long? GetPackedSourceLength()
        {
            if (!signals.Exists(signal => signal.Format is SignalStorageFormat.Sf310Bit or SignalStorageFormat.Sf311Bit))
                return null;

            // WFDB reports the declared end in native vector units, including high-resolution mode.
            long end = (long)PInvoke.GetNativeTime("e").Value;
            return end > 0 ? end : null;
        }

        internal static int GetFrameWidth(IReadOnlyList<Signal> signals)
        {
            int width = 0;
            foreach (var signal in signals)
            {
                if (signal.SamplesPerFrame <= 0)
                    throw new InvalidOperationException("The record contains a channel without a valid frame width.");
                width = checked(width + signal.SamplesPerFrame);
            }
            return width;
        }

        /// <summary>
        /// Resets the signal input file pointers so that the next samples returned by <see cref="Signal.ReadNext(int)"/> and <see cref="Record.GetSamples"/> 
        /// </summary>
        /// <param name="t">The new pointer position.</param>
        public void Seek(Time t)
        {
            EnsureInput();
            var ret = PInvoke.isigsettime(t);
            if (ret == -1)
            {
                throw new InvalidOperationException("EOF reached or improper seek.");
            }
            else
            {
                foreach (var signal in signals)
                    signal.SetCurrentTime(t);
            }
        }

        /// <summary>
        /// Sets the current time (pointer) for the specified group.
        /// </summary>
        /// <param name="group">The group's number</param>
        /// <param name="t">The new time.</param>
        public static void SetGroupTime(int group, Time t)
        {
            var ret = PInvoke.isgsettime(group, t);
            if (ret == -1)
                throw new InvalidOperationException("EOF reached or improper seek.");
            else if (ret == -2)
                throw new InvalidOperationException("Incorrect signal group number specified.");
        }

        /// <summary>
        /// Opens the current record and fetches its information from the hard disk.
        /// </summary>
        public void Open()
        {
            EnsureInput();
            lock (syncLock)
            {
                try
                {
                    this.signals = Signal.GetSignals(this);
                    
                    // Loading the info string
                    this.Info = string.Empty;

                    IntPtr infoPtr = PInvoke.getinfo(this.Name);
                    while (true)
                    {
                        this.Info += Marshal.PtrToStringAnsi(infoPtr) + "\n";
                        infoPtr = PInvoke.getinfo(null);
                        if (infoPtr == IntPtr.Zero)
                            break;
                    }
                    
                    this.Info = this.Info.TrimEnd('\n');

                    // The input is already open. Rereading a multi-segment header here attempts to nest it.
                    this.SamplingFrequency = PInvoke.sampfreq(null) / PInvoke.getspf();
                    this.IsNew = false;
                }
                catch (Exception)
                {
                    this.signals = new List<Signal>();
                    this.Info = string.Empty;
                    throw;
                }
            }
        }

        #endregion

        #region Static and overriden Methods

        public IEnumerator<Signal> GetEnumerator()
        {
            return this.Signals.GetEnumerator();
        }

        public int CompareTo(Record other)
        {
            return this.Name.CompareTo(other.Name);
        }

        public bool Equals(Record other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return other.Name == Name;
        }

        public override string ToString()
        {
            return this.Name;
        }

        public void Dispose()
        {
            if (output != null)
            {
                output.Dispose();
                this.signals.Clear();
                return;
            }

            foreach (var signal in Signals)
            {
                signal.Dispose();
            }

            this.signals.Clear();
            this.Info = string.Empty;
            this.SamplingFrequency = 0;
            this.IsNew = true;
            Wfdb.Quit();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        public static bool operator ==(Record value1, Record value2)
        {
            return value1.Equals(value2);
        }

        public static bool operator !=(Record value1, Record value2)
        {
            return !value1.Equals(value2);
        }

        public static implicit operator string(Record value)
        {
            return value.Name;
        }

        public static implicit operator Record(string value)
        {
            return new Record(value);
        }

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(null, obj)) return false;
            if (ReferenceEquals(this, obj)) return true;
            if (obj.GetType() != typeof(Record)) return false;
            return Equals((Record)obj);
        }

        public override int GetHashCode()
        {
            return (name != null ? name.GetHashCode() : 0);
        }

        #endregion

        #region Consts
        /// <summary>
        /// Gets the maximum allowed length of record name.
        /// </summary>
        public const int MaxRecordNameLength = 50;

        #endregion
    }
}
