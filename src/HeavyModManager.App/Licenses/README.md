# Third-party license texts

One SPDX license text per file, named `<SPDX id>.txt`. The build allows a dependency only if its license has a text here, and embeds these texts for the in-app license list.

When a new dependency fails the build with an unknown license, add its text with [REUSE](https://reuse.software/):

```sh
uvx --from "reuse[charset-normalizer]" reuse download <SPDX id> -o src/HeavyModManager.App/Licenses/<SPDX id>.txt
```

Check the license first: a dependency must be free and compatible with HMM's GPLv3.
