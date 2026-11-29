<#
  Лаб. 10: прибирає відкриті секрети з aspirate-output.

  aspirate шифрує (aspirate-state.json) і кладе в Secret лише ConnectionStrings__*, MSSQL_SA_PASSWORD і
  POSTGRES_PASSWORD. Решта параметрів-секретів AppHost (ключ JWT, пароль адміністратора Auth Service, client secret
  Aggregator, паролі MongoDB / Redis / RabbitMQ / Keycloak) потрапила б у configMapGenerator kustomization.yaml —
  тобто у відкритий ConfigMap і в git.

  Скрипт для кожного ресурсу:
    1) переносить такі ключі з configMapGenerator у файл .<ресурс>.extra.secrets (у .gitignore);
    2) додає secretGenerator <ресурс>-extra-secrets, що читає цей файл;
    3) додає secretRef <ресурс>-extra-secrets в envFrom Deployment / StatefulSet.
  Повторний запуск нічого не змінює. Запускати після кожного aspirate generate:

    cd Platform.AppHost
    aspirate generate ...
    pwsh ./aspirate-protect-secrets.ps1      # або: powershell -ExecutionPolicy Bypass -File .\aspirate-protect-secrets.ps1
    aspirate apply ...
#>
param(
    [string]$OutputPath = (Join-Path $PSScriptRoot 'aspirate-output'),
    [string]$SecretKeyPattern = '(?i)(password|secret|_pass$|apikey|api_key|token)'
)

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$total = 0

foreach ($dir in Get-ChildItem -Path $OutputPath -Directory) {
    $name = $dir.Name
    $kustomization = Join-Path $dir.FullName 'kustomization.yaml'
    if (-not (Test-Path $kustomization)) { continue }

    $lines = [System.Collections.Generic.List[string]]([System.IO.File]::ReadAllLines($kustomization))
    $secretName = "$name-extra-secrets"
    $secretFile = ".$name.extra.secrets"
    $moved = New-Object System.Collections.Generic.List[string]

    # 1) literals configMapGenerator: "    - KEY=VALUE"
    $inLiterals = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match '^\s*literals:\s*$') { $inLiterals = $true; continue }
        if ($inLiterals -and $line -notmatch '^\s+- ') { $inLiterals = $false }
        if ($inLiterals -and $line -match '^\s+- ([^=]+)=(.*)$') {
            $key = $Matches[1]
            $value = $Matches[2]                 # до наступного -match: він перезаписує $Matches
            if ($key -match $SecretKeyPattern -and $key -notmatch '(?i)_USERNAME$') {
                $moved.Add("$key=$value")
                $lines.RemoveAt($i); $i--
            }
        }
    }

    if ($moved.Count -eq 0) { continue }

    # 2) файл зі значеннями (не потрапляє в git) і secretGenerator
    $secretPath = Join-Path $dir.FullName $secretFile
    $values = [ordered]@{}
    if (Test-Path $secretPath) {
        foreach ($l in [System.IO.File]::ReadAllLines($secretPath)) { if ($l -match '^([^=]+)=(.*)$') { $values[$Matches[1]] = $Matches[2] } }
    }
    foreach ($l in $moved) { if ($l -match '^([^=]+)=(.*)$') { $values[$Matches[1]] = $Matches[2] } }   # нові значення перекривають старі
    $empty = @($values.Keys | Where-Object { [string]::IsNullOrEmpty($values[$_]) })
    if ($empty.Count -gt 0) { Write-Warning "${name}: порожні значення $($empty -join ', ') — перезапустіть aspirate generate" }
    [System.IO.File]::WriteAllLines($secretPath, [string[]]($values.Keys | ForEach-Object { "$_=$($values[$_])" }), $utf8)

    if (-not ($lines -match [regex]::Escape("name: $secretName"))) {
        $hasSecretGenerator = $lines -match '^secretGenerator:\s*$'
        if (-not $hasSecretGenerator) { $lines.Add(''); $lines.Add('secretGenerator:') }
        $lines.Add("- name: $secretName")
        $lines.Add('  envs:')
        $lines.Add("  - $secretFile")
    }
    [System.IO.File]::WriteAllLines($kustomization, [string[]]$lines, $utf8)

    # 3) envFrom -> secretRef у Deployment / StatefulSet
    foreach ($workloadFile in @('deployment.yaml', 'statefulset.yaml')) {
        $workload = Join-Path $dir.FullName $workloadFile
        if (-not (Test-Path $workload)) { continue }
        $w = [System.Collections.Generic.List[string]]([System.IO.File]::ReadAllLines($workload))
        if ($w -match [regex]::Escape("name: $secretName")) { continue }
        for ($i = 0; $i -lt $w.Count; $i++) {
            if ($w[$i] -match '^(\s*)- configMapRef:\s*$') {
                $indent = $Matches[1]
                $w.Insert($i + 2, "$indent- secretRef:")
                $w.Insert($i + 3, "$indent    name: $secretName")
                break
            }
        }
        [System.IO.File]::WriteAllLines($workload, [string[]]$w, $utf8)
    }

    $total += $moved.Count
    Write-Host ("{0,-20} -> {1}: {2}" -f $name, $secretName, (($moved | ForEach-Object { $_.Split('=')[0] }) -join ', '))
}

Write-Host "Перенесено у Secrets: $total ключ(ів). Файли .*.extra.secrets не комітяться (.gitignore)."
