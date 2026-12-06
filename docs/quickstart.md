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

For formats 310 and 311, `Record.GetSamples()` and `Signal.ReadToEnd()` stop at the end declared in the header in both resolution modes. Resampled reads stop at the last source-sample timestamp, since a later interpolation could use a packed padding value. `Signal.ReadNext(count)` requires the full count to fit before that boundary.

Call `Record.Seek()` before continuing sequential vector reads if you change resolution partway through a packed record, change an active resampling frequency, or switch from reading raw frames to reading resampled vectors. WFDB's native position does not expose the buffered vector or interpolation position for those transitions.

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

Use `Record.Create` to start a single-segment output record. Add and remove channels before the first frame, which freezes the layout and frame rate. The writer supports formats 8, 16, 24, 32, 61, 80, 160, 212, 310, and 311. Each signal group has its own file and format.

```csharp
using WfdbCsharpWrapper;

using var output = Record.Create("capture", samplingFrequency: 250);
output.AddSignal();
output.AddSignal();
output.WriteFrame([291, -300]);
output.WriteFrame([-10, 2048]);
output.Save();
```

`Save()` finishes writing and publishes `capture.dat` followed by `capture.hea` in the requested directory. Disposing an unsaved output record discards its staged files. Use a record name of up to 50 ASCII letters, digits, or underscores. The parameterless `AddSignal()` selects format 16. Use `AddSignal(SignalStorageFormat.Sf212Bit)` for format 212, or pass a `Signal` to supply channel metadata.

Channels in the example share group 0. Call `AddSignal(SignalStorageFormat.Sf80Bit, group: 1)` to start a second group in format 80. Subsequent channels can stay in group 1 or start group 2. `Save()` publishes `capture.dat`, `capture_1.dat`, and any additional group files before the header. `WriteFrame()` takes samples in channel order across the whole record.

Set `Signal.SamplesPerFrame` before adding an oversampled channel. If channels 0 and 1 have two and one samples per frame, respectively, `WriteFrame([10, 11, 20])` writes the two samples for channel 0 followed by the one for channel 1. At a record frame rate of 125 Hz, those channels sample at 250 Hz and 125 Hz, respectively.

Format 8 stores differences between successive samples on each channel. Each difference must be between −128 and +127, including differences between samples within a frame. Format 8 has no missing-sample marker. If a format 8 sample is missing or its difference is out of range, `WriteFrame()` rejects the entire frame and you can correct it and retry.

| Formats | Digital value range | Stored missing value |
| --- | --- | --- |
| 80 | -127 through 127 | -128 |
| 310, 311 | -511 through 511 | -512 |
| 212 | -2047 through 2047 | -2048 |
| 16, 61, 160 | -32767 through 32767 | -32768 |
| 24 | -8388607 through 8388607 | -8388608 |
| 32 | -2147483647 through 2147483647 | -2147483648 |

For the formats in the table, use `Sample.InvalidSampleAduValue` to write a missing sample. WFDB reserves that API value (`-32768`) even for formats 24 and 32, whose on-disk missing markers differ. Values for offset-binary formats are expressed as signed ADUs.

Call `source.CreateOutput("capture")` on an open input record to reuse its channel metadata, signal groups, and frame rate. Pass a supported format explicitly to convert the encoding of every group. Use `source.GetFrames(count)` to read each channel’s full set of digital samples in the same order that `WriteFrame()` expects. For unresampled packed reads, `GetFrames()` uses the header's frame count so tail padding stays out of a copy. `GetSamples(count)` reads one value per channel through WFDB’s `getvec` API.

An input record can stay open while you write a different record. Interleave the calls on one thread or serialize them within the process. WFDB allows one active signal output session, and calling `Wfdb.Quit()` closes it along with the input session. Save or dispose the output before disposing an open input `Record`. After saving, you can close the source and open the destination to read its samples. [WFDB signal formats](https://wfdb.io/spec/signal-files.html) · [WFDB header specification](https://wfdb.io/spec/header-files.html)

## Run the WFDB Programmer's Guide examples

The example project has commands for all ten numbered examples in the WFDB Programmer's Guide. The ports follow the C programs in the WFDB 10.7.0 source bundle. [Upstream examples](https://physionet.org/physiotools/wpg/wpg_toc.htm) · [WFDB 10.7.0 source](https://physionet.org/content/wfdb/10.7.0/)

Make the native WFDB library available to the application. Run these commands from the repository root after copying `100s.hea`, `100s.dat`, and `100s.atr` from `examples/WfdbCsharpWrapper.Examples/data/` to the root. The annotation commands then write beside the copy. Pass record paths without extensions.

```sh
dotnet run --project examples/WfdbCsharpWrapper.Examples -- example1 100s atr filtered
dotnet run --project examples/WfdbCsharpWrapper.Examples -- example2 100s
dotnet run --project examples/WfdbCsharpWrapper.Examples -- example3 atr 100s
dotnet run --project examples/WfdbCsharpWrapper.Examples -- example4 atr 100s
dotnet run --project examples/WfdbCsharpWrapper.Examples -- example5 100s
dotnet run --project examples/WfdbCsharpWrapper.Examples -- example6 100s dif
dotnet run --project examples/WfdbCsharpWrapper.Examples -- example7 100s fir 0 0.1 0.5 0.5
dotnet run --project examples/WfdbCsharpWrapper.Examples -- example8 capture
dotnet run --project examples/WfdbCsharpWrapper.Examples -- example9 atr 100s N
dotnet run --project examples/WfdbCsharpWrapper.Examples -- example10 100s
```

| Example | Result |
| --- | --- |
| 1 | Writes beat annotations to `100s.filtered` with their type set to normal. |
| 2 | Translates the MIT-format `atr` annotations into `100s.aha` through native WFDB. |
| 3 | Prints annotations with times, types, and auxiliary text. |
| 4 | Prints an R-R interval histogram with a bin for intervals of at least three seconds. |
| 5 | Prints the channel numbers, file names, calibration, storage formats, and sample counts. |
| 6 | Writes up to 1,000 frames of differences in format 8. The first difference uses a zero previous sample. |
| 7 | Writes a format 16 FIR-filtered record. Omitting the coefficients applies a single coefficient of 1. |
| 8 | Creates a format 16 record from generated samples. |
| 9 | Prints the baseline-subtracted average around beats of the selected annotation type. |
| 10 | Runs the upstream example QRS detector and writes `100s.qrs`. |

Examples 2 and 10 use fixed output annotator names. Running either again replaces its output annotation file.

## Run the WFDB utility examples

Run from the repository root with the native WFDB library available. These commands use the bundled record directly because they only read it. Run the examples project without arguments or with `--help` to list the available commands.

```sh
dotnet run --project examples/WfdbCsharpWrapper.Examples -- exannstr
dotnet run --project examples/WfdbCsharpWrapper.Examples -- exgetann atr examples/WfdbCsharpWrapper.Examples/data/100s 5
dotnet run --project examples/WfdbCsharpWrapper.Examples -- exgetvec examples/WfdbCsharpWrapper.Examples/data/100s 5
dotnet run --project examples/WfdbCsharpWrapper.Examples -- pgain examples/WfdbCsharpWrapper.Examples/data/100s
dotnet run --project examples/WfdbCsharpWrapper.Examples -- psamples examples/WfdbCsharpWrapper.Examples/data/100s 5
dotnet run --project examples/WfdbCsharpWrapper.Examples -- psamplex examples/WfdbCsharpWrapper.Examples/data/100s 250 1 0.1
dotnet run --project examples/WfdbCsharpWrapper.Examples -- wfdbversion
```

| Utility | Result |
| --- | --- |
| `exannstr` | Lists annotation codes, mnemonics, and descriptions from the native and managed APIs. |
| `exgetann` | Compares native and managed annotation reads. The optional count defaults to 10, and an optional start sample can follow it. |
| `exgetvec` | Compares native and managed sample vectors. The optional count defaults to 10, and an optional start sample can follow it. |
| `pgain` | Prints channel gains from native descriptors and managed signals. |
| `psamples` | Prints digital and physical values, plus microvolts for channels measured in millivolts. The optional count defaults to 10. |
| `psamplex` | Compares native and managed reads at the requested rate in Hz. Start and duration accept WFDB times, with each defaulting to one second. |
| `wfdbversion` | Prints the loaded native WFDB version through both APIs. |

## Run the writing examples

Run from the repository root with the native library available to the example application. Pass record paths without extensions. The following commands create `capture`, copy up to ten frames to `capture_copy`, and write `capture_copy.notes`. Choose a new annotator name to preserve an existing annotation file.

```sh
dotnet run --project examples/WfdbCsharpWrapper.Examples -- example8 capture
dotnet run --project examples/WfdbCsharpWrapper.Examples -- exputvec capture capture_copy
dotnet run --project examples/WfdbCsharpWrapper.Examples -- exputann capture_copy notes
```

The record creation and copy examples follow the upstream programmer’s guide. [Example 8](https://physionet.org/physiotools/wpg/wpg_57.htm) · [Signal copy example](https://physionet.org/physiotools/wpg/wpg_20.htm#putvec)
