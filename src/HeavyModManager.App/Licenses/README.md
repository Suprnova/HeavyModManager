# Third-party license texts

One SPDX license text per file, named `<SPDX id>.txt`. The build allows a dependency only if its license has a text here, and embeds these texts for the in-app license list.

When a new dependency fails the build with an unknown license, add its text with [REUSE](https://reuse.software/):

```sh
uvx --from "reuse[charset-normalizer]" reuse download <SPDX id> -o src/HeavyModManager.App/Licenses/<SPDX id>.txt
```

Check the license first: a dependency must be free and compatible with HMM's GPLv3.

## Beyond the package list

Some code is compiled into the app without a package entry of its own, so `ThirdPartyLicensesViewModel` adds it to the list by hand:

- The .NET runtime, with the runtime's third-party notices.
- The libraries inside Skia's and HarfBuzz's native binaries, with their third-party notices.
- The Inter font inside `Avalonia.Fonts.Inter`, under OFL-1.1. Its copyright line is copied from the font, so check it when Avalonia updates Inter.

The build embeds both notices files straight from the restored packages (`Microsoft.DotNet.ILCompiler` and `SkiaSharp.NativeAssets.Win32`), and fails if either is missing. When a new dependency bundles code of its own, such as a native library or a font, add it to that list too.
