if (-not $env:ResearchDesk__ConnectionString) { throw 'Set ResearchDesk__ConnectionString to a dedicated PostgreSQL database first. See README.' }
$taskRoot = Split-Path -Parent $PSScriptRoot
dotnet run --project (Join-Path $taskRoot 'backend/ResearchDesk.csproj') --no-launch-profile --urls http://127.0.0.1:5189
