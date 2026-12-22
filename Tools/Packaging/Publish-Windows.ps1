#Requires -Version 7.0

# GitHub 릴리스에 올릴 ZIP 두 개를 만든다. 업로드는 하지 않는다.
[CmdletBinding()]
param(
    [string]$OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not $IsWindows) {
    throw 'Windows에서 실행해야 합니다.'
}
$workspaceRootPath = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine($PSScriptRoot, '..', '..'))
$artifactRootPrefix = [System.IO.Path]::Combine($workspaceRootPath, '.artifacts') + [System.IO.Path]::DirectorySeparatorChar
[xml]$buildProperties = [System.IO.File]::ReadAllText([System.IO.Path]::Combine($workspaceRootPath, 'Directory.Build.props'))
$applicationVersion = $buildProperties.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
if ($applicationVersion -notmatch '^\d+\.\d+\.\d+$') {
    throw "바통 버전을 읽을 수 없습니다: $applicationVersion"
}
if (-not $PSBoundParameters.ContainsKey('OutputDirectory')) {
    $OutputDirectory = ".artifacts/Packages/Baton-$applicationVersion-win-x64"
}
$outputDirectoryPath = [System.IO.Path]::TrimEndingDirectorySeparator([System.IO.Path]::GetFullPath($OutputDirectory, $workspaceRootPath))
if (-not $outputDirectoryPath.StartsWith($artifactRootPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw '릴리스 파일은 저장소의 .artifacts 안에 만들어야 합니다.'
}
if (Test-Path -LiteralPath $outputDirectoryPath) {
    throw "폴더가 이미 있습니다. 지우거나 다른 새 경로를 지정하세요: $outputDirectoryPath"
}

$buildDirectoryPath = [System.IO.Path]::Combine($outputDirectoryPath, 'build')
$dotnetArtifactPath = [System.IO.Path]::Combine($buildDirectoryPath, 'dotnet-artifacts')

function Publish-Project([string]$projectName, [string]$destinationPath) {
    $projectPath = [System.IO.Path]::Combine($workspaceRootPath, $projectName, "$projectName.csproj")
    $publishDirectoryPath = [System.IO.Path]::Combine($buildDirectoryPath, 'publish', $projectName)
    $publishArguments = @('publish', $projectPath, '--configuration', 'Release', '--runtime', 'win-x64', '--self-contained', 'true', '--output', $publishDirectoryPath, '--artifacts-path', $dotnetArtifactPath, '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true', '-p:DebugType=embedded')
    & dotnet @publishArguments | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "$projectName publish에 실패했습니다. 종료 코드: $LASTEXITCODE"
    }
    # SkiaSharp와 HarfBuzzSharp는 네이티브 디버그 기호를 EXE 옆에 남긴다.
    $publishedNames = @(Get-ChildItem -LiteralPath $publishDirectoryPath -Force | Where-Object { $_.Extension -ne '.pdb' } | ForEach-Object Name)
    if (($publishedNames -join ', ') -ne "$projectName.exe") {
        throw "$projectName publish 결과가 단일 EXE가 아닙니다: $($publishedNames -join ', ')"
    }
    [System.IO.File]::Copy([System.IO.Path]::Combine($publishDirectoryPath, "$projectName.exe"), [System.IO.Path]::Combine($destinationPath, "$projectName.exe"), $false)
}

# 빌드에 쓴 패키지에 들어 있던 라이선스와 고지 원문을 모은다. 패키지를 바꿔도 목록을 따로 고치지 않는다.
function Copy-Licenses([string]$projectName, [string]$destinationPath) {
    $assetsPath = [System.IO.Path]::Combine($dotnetArtifactPath, 'obj', $projectName, 'project.assets.json')
    $assets = [System.IO.File]::ReadAllText($assetsPath) | ConvertFrom-Json -AsHashtable
    $packageRootPath = @($assets.packageFolders.Keys)[0]
    $packagePaths = @($assets.libraries.Values | Where-Object { $_.type -eq 'package' } | ForEach-Object { $_.path })
    $runtimePaths = @($assets.project.frameworks.Values | ForEach-Object { $_['downloadDependencies'] } | Where-Object { $_ -and $_.name -eq 'Microsoft.NETCore.App.Runtime.win-x64' } | ForEach-Object { "$($_.name.ToLowerInvariant())/$($_.version.Trim('[', ']').Split(',')[0].Trim())" })
    if ($runtimePaths.Count -eq 0) {
        throw "$projectName 에 포함한 .NET 런타임을 찾을 수 없습니다: $assetsPath"
    }
    foreach ($packagePath in ($packagePaths + $runtimePaths | Sort-Object -Unique)) {
        # 다른 운영체제용 네이티브 파일은 배포하지 않는다.
        if ($packagePath -match '\.nativeassets\.(linux|macos|webassembly)/') {
            continue
        }
        $licenseFiles = @(Get-ChildItem -LiteralPath ([System.IO.Path]::Combine($packageRootPath, $packagePath)) -File | Where-Object { $_.Name -match '^(licen[sc]e|third-?party-?notices?)(\.|$)' })
        foreach ($licenseFile in $licenseFiles) {
            $licenseDirectoryPath = [System.IO.Path]::Combine($destinationPath, 'Licenses', $packagePath.Replace('/', '-'))
            $null = [System.IO.Directory]::CreateDirectory($licenseDirectoryPath)
            [System.IO.File]::Copy($licenseFile.FullName, [System.IO.Path]::Combine($licenseDirectoryPath, $licenseFile.Name), $true)
        }
    }
}

function New-Package([string]$packageName, [string[]]$projectNames) {
    $packageDirectoryPath = [System.IO.Path]::Combine($outputDirectoryPath, $packageName)
    $null = [System.IO.Directory]::CreateDirectory($packageDirectoryPath)
    foreach ($projectName in $projectNames) {
        Publish-Project $projectName $packageDirectoryPath
        Copy-Licenses $projectName $packageDirectoryPath
    }
    [System.IO.File]::Copy([System.IO.Path]::Combine($workspaceRootPath, 'LICENSE'), [System.IO.Path]::Combine($packageDirectoryPath, 'LICENSE'), $false)
    [System.IO.File]::Copy([System.IO.Path]::Combine($workspaceRootPath, 'Docs', 'ThirdPartyNotices.md'), [System.IO.Path]::Combine($packageDirectoryPath, 'ThirdPartyNotices.md'), $false)
    $archivePath = [System.IO.Path]::Combine($outputDirectoryPath, "$packageName-$applicationVersion-win-x64.zip")
    [System.IO.Compression.ZipFile]::CreateFromDirectory($packageDirectoryPath, $archivePath)
    return $archivePath
}

Push-Location -LiteralPath $workspaceRootPath
try {
    # 앱과 MCP는 같은 폴더의 Baton.Server.exe를 로컬 서버로 켠다. 세 파일을 한 폴더로 묶는다.
    $applicationArchivePath = New-Package 'Baton' @('Baton', 'Baton.Mcp', 'Baton.Server')
    $serverArchivePath = New-Package 'Baton.Server' @('Baton.TeamServer')
} finally {
    Pop-Location
}
Write-Output "릴리스 태그: v$applicationVersion"
Write-Output "릴리스 파일: $applicationArchivePath"
Write-Output "릴리스 파일: $serverArchivePath"
