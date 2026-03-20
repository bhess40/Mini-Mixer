# Packaging Mini Mixer

## Goals

- Publish a self-contained Windows build users can run without installing .NET.
- Generate an installer that upgrades existing installs cleanly.
- Keep versioned publish artifacts for rollback or patch testing.

## Recommended update model

- Keep the same Inno Setup `AppId` for every release.
- Keep the install directory stable: `Program Files\Mini Mixer`.
- Bump `<Version>` in `MiniMixerApp.csproj` for each release.
- Rebuild the installer with the new version. Inno Setup will upgrade the existing install in place.

This is the simplest path to shipping updates without changing your user workflow.

## Build publish output

From the repo root:

```powershell
.\packaging\build-release.ps1 -NoInstaller
```

This creates a versioned publish folder like:

```text
artifacts\publish\win-x64\0.1.0\
```

## Build installer

1. Install [Inno Setup](https://jrsoftware.org/isinfo.php)
2. Make sure `iscc.exe` is available in `PATH`
3. Run:

```powershell
.\packaging\build-release.ps1
```

That produces:

```text
artifacts\installer\0.1.0\MiniMixer-Setup-0.1.0.exe
```

## Release checklist

1. Update `<Version>` in `MiniMixerApp.csproj`
2. Run the publish/installer build
3. Test install on a clean machine or VM
4. Test upgrade over an older installer build
5. Verify profiles/scenes remain intact after upgrade
