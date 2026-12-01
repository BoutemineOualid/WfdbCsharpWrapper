# Work with WFDB records from C#

Add a project reference to [`WfdbCsharpWrapper.csproj`](../src/WfdbCsharpWrapper/WfdbCsharpWrapper.csproj) from your .NET application and follow [native setup](native-setup.md). If the library is available only to the test host, make it available to your application too.

The example uses the [bundled `100s` record](../examples/WfdbCsharpWrapper.Examples/data/) and assumes you run from the repository root. Pass WFDB the record path without the `.hea` extension. Keep `100s.hea`, `100s.dat`, and `100s.atr` together.

## Read signal samples and annotations

```csharp
using System;
using WfdbCsharpWrapper;

const string recordName = "examples/WfdbCsharpWrapper.Examples/data/100s";

using (var waveform = new Record(recordName))
{
    waveform.Open();
    var signal = waveform[0];
    Console.WriteLine($"{signal.Description} at {waveform.SamplingFrequency.Value} Hz");

    foreach (var sample in signal.ReadNext(3))
        Console.WriteLine(sample.Adu);
}

var annotator = new Annotator { Name = "atr", Stat = Stat.Read };
annotator.Open(recordName);
try
{
    foreach (var annotation in annotator.ReadNext(3))
        Console.WriteLine($"{(int)annotation.Time} {annotation.Type}");
}
finally
{
    annotator.Close();
    Wfdb.Quit();
}
```

`Sample.Adu` is the digital sample value in A/D units. The annotation time is a sample index from the start of the record. For `100s`, divide the index by 360.0 to get elapsed seconds.

The example closes the signal session before opening annotations because WFDB maintains shared state in the process. See the [interop notes](interop.md) for lifecycle details.

## Write annotations

Open an `Annotator` with `Stat.Write` and a name that becomes the annotation file extension. This example creates `reviewed.notes` in the current directory. Opening the stream replaces any existing file at that path.

```csharp
using WfdbCsharpWrapper;

var annotator = new Annotator { Name = "notes", Stat = Stat.Write };
annotator.Open("reviewed");
try
{
    annotator.Write(new Annotation { Time = 120, Type = AnnotationCode.Normal });
    annotator.Write(new Annotation { Time = 240, Type = AnnotationCode.Note, Aux = "Reviewed" });
}
finally
{
    annotator.Close();
}
```

Use nonnegative sample indices and write in ascending order by sample index, signed annotator number, then channel. Annotations can share a sample index when their annotator number or channel differs. Call `Close()` to finish the file. To read it back, open the same record and extension with `Stat.Read`.

`Annotation.CompareTo` compares sample indices, so sorted sets using the default comparer treat annotations at the same sample as one entry. `Annotation.Equals` and the equality operators compare sample index, type, and annotator number. When preparing annotations for `Write`, sort explicitly by the three write-order fields above.

WFDB interprets leading `Note` annotations at sample zero with subtype zero as file metadata. Place ordinary notes after sample zero or give them a nonzero subtype.

## Write digital signals

Use `Record.Create` to start a single-segment output record. Add and remove channels before the first frame, which freezes the layout and sampling rate. The first encoder supports format 16 with one digital sample per channel per frame.

```csharp
using WfdbCsharpWrapper;

using var output = Record.Create("capture", samplingFrequency: 250);
output.AddSignal();
output.AddSignal();
output.WriteFrame([291, -300]);
output.WriteFrame([-10, 2048]);
output.Complete();
```

`Complete()` publishes `capture.dat` followed by `capture.hea` in the requested directory and preserves any existing files. Disposing an incomplete output record discards its staged files. Use a record name of up to 50 ASCII letters, digits, or underscores. Samples are signed 16-bit ADU values, with `-32768` representing a missing sample. The parameterless `AddSignal()` uses a generic channel name and no amplitude calibration. Pass a `Signal` to supply channel metadata.

Call `source.CreateOutput("capture")` on an open input record to reuse its channel metadata, sampling frequency, and formats. If the source format has no encoder, pass `SignalStorageFormat.Sf16Bit` to choose format 16 explicitly. Read frames from the source and pass the digital samples to the destination in channel order.

An output record uses managed file I/O, so an input record can stay open while a different record is being written. Use one producer per output record. After completion, close the source and open the destination as a new input record to read its samples. [WFDB signal formats](https://wfdb.io/spec/signal-files.html) · [WFDB header specification](https://wfdb.io/spec/header-files.html)
