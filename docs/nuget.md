# WfdbCsharpWrapper NuGet package

The package contains the managed .NET 10 wrapper. Install the WFDB C library for your application’s operating system and architecture. The test-only native binaries are separate. [Native WFDB setup](https://github.com/BoutemineOualid/WfdbCsharpWrapper/blob/master/docs/native-setup.md)

## Download and install

Download the `.nupkg` from a [GitHub Release](https://github.com/BoutemineOualid/WfdbCsharpWrapper/releases) or a successful [GitHub Actions run](https://github.com/BoutemineOualid/WfdbCsharpWrapper/actions). Extract the CI artifact if it comes as a ZIP and put the `.nupkg` in a local folder. In your application directory, add the package using that folder as the source. Use the version printed in the downloaded filename.

```sh
dotnet add package WfdbCsharpWrapper --version 1.0.0 --source ./packages
```

## Build and release

Build a package locally from the repository root.

```sh
dotnet pack src/WfdbCsharpWrapper/WfdbCsharpWrapper.csproj --configuration Release --output artifacts/nuget
```

CI builds a NuGet artifact after the test matrix passes. Pull requests and pushes to `master` use a `-ci.<run>.<attempt>` suffix. Pushing a version tag such as `v1.0.0` or `v1.0.0-rc.1` uses the tag version and attaches the package to a GitHub Release. Tags with a prerelease suffix create prereleases. Packages are distributed through GitHub and can be installed from a local source.
