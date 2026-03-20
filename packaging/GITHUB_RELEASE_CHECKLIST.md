## GitHub Release Checklist

Use this file when you want to publish a new Mini Mixer installer for users.

### Current installer

- Installer:
  `C:\Users\Bryce\Downloads\mini_mixer_prototype_source\mini_mixer_src\artifacts\installer\0.1.0\MiniMixer-Setup-0.1.0.exe`
- Publish folder:
  `C:\Users\Bryce\Downloads\mini_mixer_prototype_source\mini_mixer_src\artifacts\publish\win-x64\0.1.0`

### Best distribution flow

1. Create or open your GitHub repository.
2. Go to `Releases`.
3. Click `Draft a new release`.
4. Create a tag like `v0.1.0`.
5. Set the release title to `Mini Mixer 0.1.0`.
6. Upload `MiniMixer-Setup-0.1.0.exe`.
7. Paste the release notes from `packaging\RELEASE_NOTES_0.1.0.md`.
8. Publish the release.

### Suggested notes for users

- Download the installer `.exe`.
- Run the installer.
- Launch Mini Mixer from the Start Menu or desktop shortcut.
- Future installers will upgrade the app in place.

### Before the next release

1. Bump the version in `MiniMixerApp\MiniMixerApp.csproj`.
2. Run:
   `powershell -ExecutionPolicy Bypass -File .\packaging\build-release.ps1`
3. Upload the new installer from:
   `artifacts\installer\<version>\MiniMixer-Setup-<version>.exe`

### Optional but recommended

- Add screenshots to the GitHub release page.
- Code sign the installer to reduce SmartScreen warnings.
