param(
	[Parameter(Mandatory = $true)]
	[string] $PackagePath,
	[switch] $LaunchStudio
)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Package verification requires Windows.' }
$package = (Resolve-Path -LiteralPath $PackagePath).Path
$temporaryRoot = Join-Path ([IO.Path]::GetTempPath()) "WinUiAutomation package check $([Guid]::NewGuid().ToString('N'))"
$studioPath = $null

function Invoke-DotNet {
	param([string[]] $Arguments)
	& dotnet @Arguments
	if ($LASTEXITCODE -ne 0) {
		throw "dotnet $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
	}
}

try {
	Add-Type -AssemblyName System.IO.Compression.FileSystem
	$archive = [IO.Compression.ZipFile]::OpenRead($package)
	try {
		$nuspec = @($archive.Entries | Where-Object { $_.FullName -like '*.nuspec' })
		if ($nuspec.Count -ne 1) { throw 'Expected one package manifest.' }
		$reader = [IO.StreamReader]::new($nuspec[0].Open())
		try { [xml] $manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
		$version = [string] $manifest.package.metadata.version
		if ($manifest.package.metadata.id -ne 'UiAutomation.Windows') { throw 'Incorrect package ID.' }
		foreach ($required in @(
			'Dependency', 'Template'
		)) {
			if ($required -notin @($manifest.package.metadata.packageTypes.packageType.name)) {
				throw "Missing package type: $required"
			}
		}
		foreach ($required in @(
			'lib/net10.0-windows7.0/UiAutomation.Windows.dll',
			'buildTransitive/UiAutomation.Windows.targets',
			'tools/win-x64/WinUiAutomation.Studio.exe',
			'templates/WinUiAutomation.GeneratedApp/.template.config/template.json',
			'templates/WinUiAutomation.GeneratedApp/WinUiAutomation.GeneratedApp.csproj',
			'templates/WinUiAutomation.GeneratedApp/Program.cs',
			'templates/WinUiAutomation.GeneratedApp/README.md'
		)) {
			if ($null -eq $archive.GetEntry($required)) { throw "Missing package file: $required" }
		}
	} finally {
		$archive.Dispose()
	}

	$feed = Join-Path $temporaryRoot 'feed'
	$hive = Join-Path $temporaryRoot 'template hive'
	$cache = Join-Path $temporaryRoot 'NuGet cache'
	$app = Join-Path $temporaryRoot 'MyAutomationApp'
	New-Item -ItemType Directory -Path $feed -Force | Out-Null
	Copy-Item -LiteralPath $package -Destination $feed
	$config = Join-Path $temporaryRoot 'NuGet.Config'
	$escapedFeed = [Security.SecurityElement]::Escape($feed)
	[IO.File]::WriteAllText($config, @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
	<clear />
	<add key="Local" value="$escapedFeed" />
	<add key="NuGet.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
	<clear />
	<packageSource key="Local"><package pattern="UiAutomation.Windows" /></packageSource>
	<packageSource key="NuGet.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
"@)

	Invoke-DotNet @('new', '--debug:custom-hive', $hive, 'install', $package)
	Invoke-DotNet @('new', '--debug:custom-hive', $hive, 'winui-automation', '-n', 'MyAutomationApp', '-o', $app)
	$project = Join-Path $app 'MyAutomationApp.csproj'
	[xml] $projectXml = Get-Content -LiteralPath $project -Raw
	if ($projectXml.Project.ItemGroup.PackageReference.Version -ne $version -or
		$projectXml.Project.ItemGroup.PackageReference.Include -ne 'UiAutomation.Windows' -or
		$projectXml.Project.ItemGroup.ProjectReference) {
		throw 'The generated project must reference this package version without repository project references.'
	}
	Invoke-DotNet @('restore', $project, '--configfile', $config, '--packages', $cache)
	Invoke-DotNet @('build', $project, '-c', 'Release', '--no-restore')
	$output = Join-Path $app 'bin\Release\net10.0-windows\win-x64'
	foreach ($native in @('UiAutoLib.dll', 'msvcp140.dll', 'vcruntime140.dll', 'vcruntime140_1.dll')) {
		$installed = Join-Path $cache "uiautomation.windows\$version\runtimes\win-x64\native\$native"
		$emitted = Join-Path $output $native
		if ((Get-FileHash -LiteralPath $installed).Hash -ne (Get-FileHash -LiteralPath $emitted).Hash) {
			throw "Incorrect generated-app native asset: $native"
		}
	}
	$runOutput = Invoke-DotNet @('run', '--project', $project, '-c', 'Release', '--no-build', '--no-restore')
	$runOutput | Write-Host
	if (($runOutput -join "`n") -notlike '*replace RunGeneratedAutomation with the copied method*') {
		throw 'The harmless starter did not print its instructions.'
	}

	$studioPath = (Invoke-DotNet @('msbuild', $project, '-nologo', '-getProperty:WinUiAutomationStudioPath') | Out-String).Trim()
	$expectedStudioPath = Join-Path $cache "uiautomation.windows\$version\tools\win-x64\WinUiAutomation.Studio.exe"
	if ($studioPath -ne $expectedStudioPath -or !(Test-Path -LiteralPath $studioPath)) {
		throw "Studio discovery did not resolve the isolated package cache: $studioPath"
	}
	Invoke-DotNet @('msbuild', $project, '-nologo', '-t:ShowAutomationStudioPath')
	if (Get-Process -Name WinUiAutomation.Studio -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $studioPath }) {
		throw 'Template restore, build, run or discovery unexpectedly launched Studio.'
	}

	$missingPath = Join-Path $temporaryRoot 'missing.exe'
	$failureOutput = & dotnet msbuild $project -nologo -t:ShowAutomationStudioPath "-p:WinUiAutomationStudioPath=$missingPath" 2>&1
	if ($LASTEXITCODE -eq 0 -or ($failureOutput -join "`n") -notlike '*Bundled WinUiAutomation Studio was not found*') {
		throw 'Missing Studio must produce an explicit error.'
	}

	if ($LaunchStudio) {
		Invoke-DotNet @('msbuild', $project, '-nologo', '-t:OpenAutomationStudio')
		$deadline = [DateTime]::UtcNow.AddSeconds(20)
		do {
			$studio = @(Get-Process -Name WinUiAutomation.Studio -ErrorAction SilentlyContinue |
				Where-Object { $_.Path -eq $studioPath -and $_.MainWindowHandle -ne 0 })
			if ($studio.Count -gt 0) { break }
			Start-Sleep -Milliseconds 250
		} while ([DateTime]::UtcNow -lt $deadline)
		if ($studio.Count -ne 1 -or !$studio[0].Responding) { throw 'The Studio launcher did not open a responsive window.' }
		Write-Host 'Verified explicit Studio launch and responsive window.'
	}

	# Compile a recorded method in the starter, but never execute its real desktop actions.
	$sample = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\templates\WinUiAutomation.GeneratedApp\Program.cs'))
	$methodStart = $sample.IndexOf('    internal static void RunGeneratedAutomation_SearchCopilot(', [StringComparison]::Ordinal)
	if ($methodStart -lt 0) { throw 'Recorded sample method was not found.' }
	$recordedMethod = $sample.Substring($methodStart, $sample.LastIndexOf('}') - $methodStart).
		Replace('RunGeneratedAutomation_SearchCopilot(', 'RunGeneratedAutomation(')
	$programPath = Join-Path $app 'Program.cs'
	$starter = [IO.File]::ReadAllText($programPath)
	$placeholderStart = $starter.IndexOf('    // Replace this entire method', [StringComparison]::Ordinal)
	if ($placeholderStart -lt 0) { throw 'Starter method was not found.' }
	[IO.File]::WriteAllText($programPath, $starter.Substring(0, $placeholderStart) + $recordedMethod + "}`n")
	Invoke-DotNet @('build', $project, '-c', 'Release', '--no-restore')
	Write-Host "Verified UiAutomation.Windows ${version}: template installation, naming, version, build, native assets, harmless run, recorded-code compilation and Studio discovery."
} finally {
	if ($studioPath) {
		Get-Process -Name WinUiAutomation.Studio -ErrorAction SilentlyContinue |
			Where-Object { $_.Path -eq $studioPath } |
			ForEach-Object { Stop-Process -Id $_.Id -Force }
	}
	if (Test-Path -LiteralPath $temporaryRoot) {
		Remove-Item -LiteralPath $temporaryRoot -Recurse -Force
	}
}