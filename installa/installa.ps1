# Installa Ghiotto su D: (o sul disco scelto). Tutto - programma, voce, modelli, dati - resta in UNA cartella.
# Non serve essere amministratore. Serve internet solo la prima volta (scarica Python, il motore voce e il riconoscimento vocale: circa 1,5 GB).
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
# (i siti da cui si scarica vogliono TLS 1.2: sui Windows non aggiornati PowerShell non lo usa da solo)
# (0 = "decide Windows": va gia' bene e non si tocca)
try {
    $tls = [Net.ServicePointManager]::SecurityProtocol
    if ($tls -ne 0 -and -not ($tls -band [Net.SecurityProtocolType]::Tls12)) { [Net.ServicePointManager]::SecurityProtocol = $tls -bor [Net.SecurityProtocolType]::Tls12 }
} catch { }
$qui = Split-Path -Parent $MyInvocation.MyCommand.Path
Write-Host ""
Write-Host "  ==== Installazione di Ghiotto ====" -ForegroundColor Cyan
Write-Host ""

# 1. dove installare: elenco dei dischi INTERNI con abbastanza spazio, si sceglie con le frecce e Invio
function Scegli([string]$titolo, [string[]]$voci, [int]$sel = 0) {
    Write-Host $titolo -ForegroundColor Cyan
    Write-Host "(frecce su/giu' per scegliere, Invio per confermare)" -ForegroundColor DarkGray
    try { [Console]::CursorVisible = $false; $top = [Console]::CursorTop } catch { $top = -1 }
    if ($top -lt 0 -or [Console]::IsInputRedirected) {
        # console particolare: si sceglie col numero
        for ($i = 0; $i -lt $voci.Count; $i++) { Write-Host ("  {0}) {1}" -f ($i + 1), $voci[$i]) }
        $n = Read-Host "Numero [Invio = 1]"; if ([string]::IsNullOrWhiteSpace($n)) { return 0 }; return [int]$n - 1
    }
    while ($true) {
        [Console]::SetCursorPosition(0, $top)
        for ($i = 0; $i -lt $voci.Count; $i++) {
            $riga = ("  {0}  " -f $voci[$i]).PadRight([Math]::Max(10, [Console]::WindowWidth - 1))
            if ($i -eq $sel) { Write-Host (" >" + $riga.Substring(2)) -ForegroundColor Black -BackgroundColor Cyan }
            else { Write-Host $riga }
        }
        $k = [Console]::ReadKey($true)
        switch ($k.Key) {
            'UpArrow'   { if ($sel -gt 0) { $sel-- } else { $sel = $voci.Count - 1 } }
            'DownArrow' { if ($sel -lt $voci.Count - 1) { $sel++ } else { $sel = 0 } }
            'Enter'     { [Console]::CursorVisible = $true; Write-Host ""; return $sel }
        }
    }
}

$interni = @(Get-CimInstance Win32_LogicalDisk -Filter "DriveType=3")
$adatti = @($interni | Where-Object { $_.FreeSpace -gt 5GB })
if ($adatti.Count -eq 0) {
    Write-Host "Nessun disco interno ha almeno 5 GB liberi. Mostro tutti i dischi: libera spazio prima, se puoi." -ForegroundColor Yellow
    $adatti = $interni
}
# C: e' "stretto" se dopo l'installazione (~4 GB) gli resterebbero meno di 20 GB: Windows ne ha bisogno
function CStretto($d) { $d.DeviceID -eq 'C:' -and ($d.FreeSpace - 4GB) -lt 20GB }
# ordine: prima D:, poi gli altri dischi (piu' spazio prima); C: per ultimo solo se e' stretto
$adatti = @($adatti | Sort-Object @{ Expression = { if ($_.DeviceID -eq 'D:') { 0 } elseif (CStretto $_) { 2 } else { 1 } } }, @{ Expression = { -$_.FreeSpace } })
$voci = @()
foreach ($d in $adatti) {
    $nome = if ($d.VolumeName) { " ($($d.VolumeName))" } else { "" }
    $nota = if (CStretto $d) { "   - sconsigliato: a Windows resterebbe poco spazio" } else { "" }
    $voci += ("{0}\Ghiotto{1}   -   {2:N0} GB liberi{3}" -f $d.DeviceID, $nome, ($d.FreeSpace / 1GB), $nota)
}
$voci += "Un'altra cartella (la scrivo io)"
$i = Scegli "Dove installo Ghiotto?" $voci
if ($i -ge $adatti.Count -or $i -lt 0) {
    $base = Read-Host "Scrivi la cartella (es. D:\Ghiotto)"
} else { $base = "$($adatti[$i].DeviceID)\Ghiotto" }
$base = $base.Trim().TrimEnd('\')
if ($base -match '^[A-Za-z]:$') { $base = "$base\Ghiotto" }
$disco = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='$($base.Substring(0,2).ToUpper())'"
if (-not $disco) { Write-Host "Il disco $($base.Substring(0,2)) non esiste." -ForegroundColor Red; exit 1 }
if ($disco.DriveType -eq 2) { Write-Host "Attenzione: $($disco.DeviceID) e' una chiavetta/disco rimovibile. Se la togli, Ghiotto non funziona." -ForegroundColor Yellow
    if ((Read-Host "Vuoi installare li' lo stesso? (s/n)") -ne 's') { exit 1 } }
if ($disco.FreeSpace -lt 5GB) { Write-Host ("Attenzione: su {0} ci sono solo {1:N1} GB liberi, ne servono circa 4." -f $disco.DeviceID, ($disco.FreeSpace / 1GB)) -ForegroundColor Yellow
    if ((Read-Host "Continuo lo stesso? (s/n)") -ne 's') { exit 1 } }
Write-Host "Installo in $base"
New-Item -ItemType Directory -Force -Path "$base\app", "$base\voce", "$base\dati", "$base\modelli" | Out-Null

# 2. chiude un Ghiotto gia' aperto (aggiornamento)
Get-Process Ghiotto -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process ghiotto_cerca -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 1

# 3. programma
Write-Host "Copio il programma..."
robocopy "$qui\app" "$base\app" /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
robocopy "$qui\voce" "$base\voce" /E /XD python cache_voce modelli /NFL /NDL /NJH /NJS /NP | Out-Null
# modelli gia' pronti nel pacchetto: la voce di Ghiotto, la comprensione delle frasi, il senso delle ricerche
robocopy "$qui\modelli" "$base\modelli" /E /NFL /NDL /NJH /NJS /NP | Out-Null
if (-not (Test-Path "$base\app\Ghiotto.exe") -or -not (Test-Path "$base\modelli\piper\ghiotto.onnx")) {
    Write-Host "La copia non e' riuscita: estrai di nuovo lo zip per intero e riprova." -ForegroundColor Red; exit 1 }

# 4. motore voce: Python "portatile" dentro la cartella (non tocca il resto del computer)
$py = "$base\voce\python\python.exe"
if (-not (Test-Path $py)) {
    Write-Host "Scarico Python (una volta sola)..."
    $zip = "$env:TEMP\py-embed.zip"
    Invoke-WebRequest "https://www.python.org/ftp/python/3.11.9/python-3.11.9-embed-amd64.zip" -OutFile $zip
    Expand-Archive $zip "$base\voce\python" -Force; Remove-Item $zip
    # abilita i pacchetti installati con pip
    $pth = Get-ChildItem "$base\voce\python\python311._pth"
    (Get-Content $pth) -replace '^#\s*import site', 'import site' | Set-Content $pth
    Add-Content $pth "..`r`n"
    Invoke-WebRequest "https://bootstrap.pypa.io/get-pip.py" -OutFile "$base\voce\get-pip.py"
    & $py "$base\voce\get-pip.py" --no-warn-script-location
    Remove-Item "$base\voce\get-pip.py"
}
Write-Host "Installo il motore voce (ascolto + voce di Ghiotto). Qualche minuto..."
$env:PIP_CACHE_DIR = "$base\voce\cache_pip"     # niente su C:
& $py -m pip install --no-warn-script-location --disable-pip-version-check -r "$base\voce\requirements_veloce.txt"
if ($LASTEXITCODE -ne 0) { Write-Host "Attenzione: il motore voce non si e' installato del tutto (internet?). Rilancia INSTALLA.cmd: riprende da dove era rimasto." -ForegroundColor Yellow }
Remove-Item -Recurse -Force "$base\voce\cache_pip" -ErrorAction SilentlyContinue

# 4b. librerie Microsoft Visual C++ (servono al motore voce). Se mancano, le installa (Windows chiede conferma).
# (se non si riesce - niente internet, conferma rifiutata - l'installazione va avanti lo stesso e lo dice)
if (-not (Test-Path "$env:SystemRoot\System32\vcruntime140_1.dll")) {
    Write-Host "Installo le librerie Microsoft Visual C++..."
    $vc = "$base\vc_redist.x64.exe"
    try {
        Invoke-WebRequest "https://aka.ms/vs/17/release/vc_redist.x64.exe" -OutFile $vc
        Start-Process $vc -ArgumentList "/install", "/quiet", "/norestart" -Wait
    } catch {
        Write-Host "Le librerie Microsoft Visual C++ non si sono installate. Se alla fine la voce non parte, rilancia INSTALLA.cmd e rispondi Si' alla richiesta di Windows." -ForegroundColor Yellow
    }
    Remove-Item $vc -ErrorAction SilentlyContinue
}

# 5. riconoscimento vocale (lo scarica la prima volta, circa 670 MB) e prova di voce e ascolto
Write-Host "Scarico il riconoscimento vocale e provo voce e ascolto (5-15 minuti la prima volta)..."
& $py "$base\voce\prepara_voce.py" --base "$base"
if ($LASTEXITCODE -ne 0) { Write-Host "Qualcosa non va nella voce: mandami i file ghiotto_voce_parla.log e ghiotto_voce_ascolta.log dalla cartella $base\logs" -ForegroundColor Yellow }

# 6. collegamenti: desktop, menu Start, avvio automatico
$sh = New-Object -ComObject WScript.Shell
foreach ($dove in @([Environment]::GetFolderPath('Desktop'), "$([Environment]::GetFolderPath('Programs'))")) {
    $l = $sh.CreateShortcut("$dove\Ghiotto.lnk")
    $l.TargetPath = "$base\app\Ghiotto.exe"; $l.WorkingDirectory = "$base\app"; $l.IconLocation = "$base\app\gatto.ico"
    $l.Description = "Ghiotto, il gatto che ricorda gli appuntamenti"; $l.Save()
}
# (l'avvio automatico all'accensione lo registra Ghiotto stesso)

Write-Host ""
Write-Host "Fatto! Ghiotto parte adesso. Lo trovi in basso a destra." -ForegroundColor Green
Start-Process "$base\app\Ghiotto.exe" -WorkingDirectory "$base\app"
