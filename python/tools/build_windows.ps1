# بناء برنامج فينيسيا (المكتبي + الويب) على أي ويندوز 10/11 64-bit من غير تسطيب أي حاجة.
# كل اللي بينزل بيتحط في فولدر _tools جنب المشروع، والناتج في فولدر OUTPUT.
# الفحص في الآخر على قاعدة تجريبية مؤقتة — مابيقربش من إعدادات أو بيانات البرنامج المتسطّب.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch { }
$env:PYTHONUTF8 = '1'; $env:PYTHONIOENCODING = 'utf-8'; $env:PYTHONNOUSERSITE = '1'
$Root = Split-Path -Parent $PSScriptRoot
$T = Join-Path $Root '_tools'; $Out = Join-Path $Root 'OUTPUT'; $Log = Join-Path $Out 'build_log.txt'
$PyVer = '3.12.8'; $InnoVer = '6.4.3'
New-Item -ItemType Directory -Force $T, $Out | Out-Null
Set-Location $Root
'' | Set-Content $Log

function Say($m) { Write-Host ''; Write-Host ('>>> ' + $m) -ForegroundColor Cyan; Add-Content -Encoding UTF8 $Log ('>>> ' + $m) }
function Get-Pkg($name, $ver) {
    $dir = Join-Path $T "$name.$ver"
    if (-not (Test-Path (Join-Path $dir 'ok'))) {
        $zip = Join-Path $T "$name.zip"
        Invoke-WebRequest -UseBasicParsing "https://api.nuget.org/v3-flatcontainer/$name/$ver/$name.$ver.nupkg" -OutFile $zip
        if (Test-Path $dir) { Remove-Item -Recurse -Force $dir }
        Expand-Archive $zip $dir -Force
        Remove-Item $zip; 'ok' | Set-Content (Join-Path $dir 'ok')
    }
    return $dir
}
function Run($exe, $argList) {
    $o = Join-Path $T 'o.txt'; $e = Join-Path $T 'e.txt'
    $p = Start-Process -FilePath $exe -ArgumentList $argList -WorkingDirectory $Root -NoNewWindow -Wait -PassThru -RedirectStandardOutput $o -RedirectStandardError $e
    Get-Content $o, $e | Add-Content -Encoding UTF8 $Log
    if ($p.ExitCode -ne 0) { Get-Content $e -Tail 15 | Write-Host; throw "failed ($($p.ExitCode)): $exe" }
}

try {
    $free = (Get-PSDrive -Name $Root.Substring(0, 1)).Free
    if ($free -and $free -lt 4GB) { throw 'Not enough free disk space (4 GB needed)' }

    Say '1/6  تنزيل بايثون وأدوات البناء (أول مرة بس)'
    $py = Join-Path (Get-Pkg 'python' $PyVer) 'tools\python.exe'
    $py32 = Join-Path (Get-Pkg 'pythonx86' $PyVer) 'tools\python.exe'
    $iscc = Join-Path (Get-Pkg 'tools.innosetup' $InnoVer) 'tools\ISCC.exe'

    Say '2/6  تنزيل المكتبات'
    Run $py '-m pip install --disable-pip-version-check -r requirements.txt -c tools\build_constraints.txt'
    Run $py32 '-m pip install --disable-pip-version-check PyKCS11 pyinstaller -c tools\build_constraints.txt'

    $ver = (Select-String -Path 'sales\__init__.py' -Pattern '^APP_VERSION = "(.*)"').Matches[0].Groups[1].Value
    foreach ($d in 'build', 'dist') { if (Test-Path $d) { Remove-Item -Recurse -Force $d } }
    $common = '--hidden-import pyodbc --hidden-import sqlalchemy.dialects.mssql.pyodbc --hidden-import sqlalchemy.dialects.sqlite.pysqlite --hidden-import xlrd --hidden-import pyxlsb --hidden-import xlwt --hidden-import msoffcrypto --collect-submodules msoffcrypto --collect-submodules pdfplumber --collect-submodules pdfminer --hidden-import bidi.algorithm'

    Say '3/6  بناء البرنامج المكتبي'
    Run $py "-m PyInstaller --noconfirm --clean --onedir --windowed --name VeneziaSales --icon assets\app.ico --version-file installer\version_info.txt --add-data assets;assets $common --paths eta_legacy --collect-submodules eta --hidden-import PyKCS11 --add-data eta_legacy\certs;certs main.py"
    $sig = '--paths eta_legacy --hidden-import PyKCS11 --hidden-import xlrd --hidden-import pyxlsb --hidden-import xlwt eta_legacy\sign_helper.py'
    Run $py "-m PyInstaller --noconfirm --onefile --console --name VeneziaSigner64 $sig"
    Run $py32 "-m PyInstaller --noconfirm --onefile --console --name VeneziaSigner32 $sig"

    Say '4/6  بناء الويب'
    Run $py "-m PyInstaller --noconfirm --clean --onedir --console --name Venezia_Web --icon assets\app.ico --add-data web\templates;web\templates --add-data web\static;web\static --add-data assets;assets --paths web --hidden-import app --hidden-import pages_full --hidden-import fin_web --hidden-import rec_web --hidden-import cost_web --hidden-import wh_web --hidden-import pay_web --hidden-import hr_web --hidden-import ent_web --hidden-import emp_web $common run_web_exe.py"

    Say '5/6  فحص البرنامج: فتح كل الشاشات على قاعدة تجريبية مؤقتة (سيبه لحد ما يخلص)'
    $tmp = Join-Path $T 'selftest'; if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp }
    New-Item -ItemType Directory -Force (Join-Path $tmp 'VeneziaSales') | Out-Null
    [IO.File]::WriteAllText((Join-Path $tmp 'VeneziaSales\connection.json'), '{"backend":"sqlite","database":"ci_local"}')
    $rep = Join-Path $Out 'selftest.txt'; Get-ChildItem $Out -Filter 'selftest.txt*' | Remove-Item -Force
    $old = $env:APPDATA; $env:APPDATA = $tmp
    try {
        $p = Start-Process (Join-Path $Root 'dist\VeneziaSales\VeneziaSales.exe') -ArgumentList "--selftest `"$rep`"" -PassThru
        if (-not $p.WaitForExit(600000)) { $p.Kill() }
    } finally { $env:APPDATA = $old }
    $ok = (Test-Path $rep) -and ((Get-Content $rep -Encoding UTF8 -Tail 1) -like 'RESULT PASS*')

    Say '6/6  ملف التسطيب'
    Run $iscc "/DAppVer=$ver installer\VeneziaSales.iss"
    Move-Item -Force (Join-Path $Root "dist\VeneziaSales_Setup_$ver.exe") (Join-Path $Out "VeneziaSales_Setup_$ver.exe")
    $webzip = Join-Path $Out "Venezia_Web_$ver.zip"; if (Test-Path $webzip) { Remove-Item $webzip }
    Compress-Archive -Path 'dist\Venezia_Web\*' -DestinationPath $webzip

    Write-Host ''
    if ($ok) { Write-Host 'BUILD OK  +  TEST PASSED' -ForegroundColor Green }
    else { Write-Host 'BUILD OK  -  BUT THE TEST FAILED: do not install it. Send me OUTPUT\selftest.txt.log' -ForegroundColor Yellow }
    if (Test-Path $rep) { Get-Content $rep -Encoding UTF8 -Tail 2 | Write-Host }
    Start-Process explorer.exe $Out
} catch {
    Write-Host ''; Write-Host ('BUILD FAILED: ' + $_.Exception.Message) -ForegroundColor Red
    Write-Host 'Send me a photo of this window + OUTPUT\build_log.txt'
    Add-Content -Encoding UTF8 $Log ('FAILED: ' + $_.Exception.Message); exit 1
}
