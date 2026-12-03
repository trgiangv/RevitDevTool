param(
    [Parameter(Mandatory)] [string]$Path,
    [string]$Lib = ''
)

$folders = @(Split-Path -Parent $Path) + @($Lib.Split(';') | Where-Object { $_ -and (Test-Path $_) })
[AppDomain]::CurrentDomain.add_AssemblyResolve({
    param($sender, $resolving)
    $name = (New-Object System.Reflection.AssemblyName($resolving.Name)).Name + '.dll'
    foreach ($folder in $folders) {
        $file = Join-Path $folder $name
        if (Test-Path $file) { return [System.Reflection.Assembly]::LoadFrom($file) }
    }
    return $null
})

try {
    [System.Reflection.Assembly]::LoadFrom($Path).GetTypes() | Out-Null
    exit 0
}
catch [System.Reflection.ReflectionTypeLoadException] {
    $failures = @($_.Exception.LoaderExceptions | Where-Object { $_ -is [System.TypeLoadException] } | ForEach-Object { $_.Message } | Select-Object -Unique)
    if ($failures.Count -eq 0) { exit 0 }
    $failures | ForEach-Object { [Console]::Error.WriteLine("error RPL001: $(Split-Path -Leaf $Path) does not load on .NET Framework: $_") }
    exit 1
}
