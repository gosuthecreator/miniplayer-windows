param([ValidateSet('run', 'build', 'publish')][string]$Task = 'run')

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'src/Miniplayer/Miniplayer.csproj'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'The .NET SDK is missing. Install it with: winget install Microsoft.DotNet.SDK.10'
}

switch ($Task) {
    'build' { dotnet build $project -c Debug }
    'run' { dotnet run --project $project -c Debug }
    'publish' {
        dotnet publish $project -c Release -r win-x64 --self-contained true `
            -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
            -o (Join-Path $PSScriptRoot 'dist')
    }
}
