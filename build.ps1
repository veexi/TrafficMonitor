$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    Write-Error "Could not find csc.exe at $csc"
    exit 1
}

Write-Host "Compiling TrafficMonitor..." -ForegroundColor Cyan
& $csc /target:winexe /r:System.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Core.dll /out:TrafficMonitor.exe Program.cs

if ($LASTEXITCODE -eq 0) {
    Write-Host "Build Succeeded! Output: TrafficMonitor.exe" -ForegroundColor Green
} else {
    Write-Error "Build Failed!"
}
