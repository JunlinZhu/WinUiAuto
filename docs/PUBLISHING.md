# Publishing

1. Build `UiAutoLib` in Release for Win32 and x64 from a Visual Studio 2026
   Developer PowerShell at the repository root:

```powershell
msbuild .\UiAutoLib\UiAutoLib.vcxproj /t:Build /p:Configuration=Release /p:Platform=Win32 /p:PlatformToolset=v143 /m
msbuild .\UiAutoLib\UiAutoLib.vcxproj /t:Build /p:Configuration=Release /p:Platform=x64 /p:PlatformToolset=v143 /m
```

Packaging accepts both Visual Studio solution outputs (`x64\Release` and
`Release` at the repository root) and standalone native project outputs
(`UiAutoLib\x64\Release` and `UiAutoLib\Release`). Solution outputs take priority
when both exist. For custom output locations, pass `-p:NativeX64PackagePath=...`
and `-p:NativeX86PackagePath=...` to `dotnet pack`.

2. Restore and build `WinUiAuto.sln` in Release.
3. Publish the self-contained .NET 10 x64 Studio bundle from a Visual Studio 2026
   Developer PowerShell at the repository root:

```powershell
msbuild .\WinUiAutomation.Studio\WinUiAutomation.Studio.csproj /restore /t:Publish /p:Configuration=Release /p:Platform=x64 /p:RuntimeIdentifier=win-x64 /p:SelfContained=true /p:PublishDir=..\artifacts\studio\win-x64\ /p:PlatformToolset=v143 /m
```

The v143 override matches CI. Omit it consistently when building with the installed
v145 toolset. Use the dedicated `artifacts\studio\win-x64` publish directory, not
the shared solution output, which can contain tests and local logs. Republish Studio
after source changes before packing.

Studio resolves `UiAutoLib.dll` from the native project's evaluated output path,
so publishing works with both standalone project builds and solution builds.

4. Pack the Windows API project:

```powershell
dotnet pack .\WinUiAuto.Windows\UiAutomation.Windows.csproj -c Release -o .\artifacts\packages
```

The `.nupkg` is the single end-user download: it includes the managed API, x86/x64
native assets, and Studio with its .NET 10 desktop runtime, app-local Visual C++ runtime,
and dependencies under `tools\win-x64`. `WinUiAuto.png` is included at the package
root and declared as the NuGet package icon. It also includes opt-in Studio launch/discovery
targets under `buildTransitive` and the portable `winui-automation` project template
under `templates`. The template's package reference is stamped with `PackageVersion`
during packing, including version overrides. The optional `.snupkg` contains library
debugging symbols, not a
second required installation. Packing fails if required native or Studio assets
are missing.

5. Verify the installed package and template before publishing:

```powershell
.\scripts\Test-NuGetPackage.ps1 -PackagePath .\artifacts\packages\UiAutomation.Windows.0.1.2.nupkg
```

This installs the actual package into an isolated template hive, restores from a
local-only source for `UiAutomation.Windows` into a fresh cache, builds and runs
the harmless starter, checks native assets and Studio discovery, and compiles a
recorded method without executing its desktop actions. It leaves the user's
installed templates and package cache unchanged and removes its temporary files.
Use `-LaunchStudio` on an interactive desktop to additionally verify the explicit
launcher; the script closes only the Studio process from its temporary cache.
Build and release CI run the noninteractive check before upload or publication.

6. Publish from GitHub Actions using NuGet Trusted Publishing (recommended).

On NuGet.org, confirm your account, then register a trusted publisher for this
repository with owner `JunlinZhu`, repository `WinUiAuto`, workflow file
`release.yml`, and environment `nuget.org`. Use the workflow filename only, not
`.github/workflows/release.yml`. Add the NuGet profile username (not email) as a
GitHub Actions secret named `NUGET_USER`. The release workflow requests a GitHub
OIDC token, exchanges it for a short-lived NuGet credential, and pushes the
verified package. No long-lived NuGet API key secret is required.

To publish, update the package version to a new unused version, then push a
matching `v<version>` tag (for example `v0.1.1`). The `publish-nuget` workflow
builds, packs, verifies, and publishes the package. NuGet versions cannot be
replaced once published. For manual command-line publishing, NuGet API keys are
still supported; keep them secure and never commit them. Package metadata points
at the canonical repository URL and declares the MIT license.
