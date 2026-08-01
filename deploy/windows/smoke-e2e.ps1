# SoftForTorg wave7 - API smoke (cashier day light)
param(
    [string]$BaseUrl = "http://127.0.0.1:5080",
    [string]$Login = "admin",
    [string]$Password = "admin"
)

$ErrorActionPreference = "Stop"
Write-Host "Smoke against $BaseUrl" -ForegroundColor Cyan

function Invoke-ApiJson {
    param(
        [string]$Method,
        [string]$Path,
        [string]$BodyJson = $null,
        [string]$AccessToken = $null
    )
    $uri = "$BaseUrl$Path"
    $headers = @{}
    if ($AccessToken) { $headers["Authorization"] = "Bearer $AccessToken" }
    if ($BodyJson) {
        $resp = Invoke-WebRequest -Method $Method -Uri $uri -Headers $headers -Body $BodyJson -ContentType "application/json; charset=utf-8" -UseBasicParsing
    } else {
        $resp = Invoke-WebRequest -Method $Method -Uri $uri -Headers $headers -UseBasicParsing
    }
    if ([string]::IsNullOrWhiteSpace($resp.Content)) { return $null }
    return ($resp.Content | ConvertFrom-Json)
}

$health = Invoke-ApiJson -Method GET -Path "/api/health"
Write-Host "Health: $($health.version) wave=$($health.wave)" -ForegroundColor Green

$loginBody = '{"login":"' + $Login + '","password":"' + $Password + '"}'
$auth = Invoke-ApiJson -Method POST -Path "/api/auth/login" -BodyJson $loginBody
$accessToken = [string]$auth.token
if ([string]::IsNullOrWhiteSpace($accessToken)) { throw "No token" }
Write-Host "Login OK: $($auth.user.displayName)" -ForegroundColor Green

$smoke = Invoke-ApiJson -Method GET -Path "/api/system/smoke" -AccessToken $accessToken
Write-Host "System smoke ok=$($smoke.ok)" -ForegroundColor $(if ($smoke.ok) { "Green" } else { "Yellow" })

$wh = @(Invoke-ApiJson -Method GET -Path "/api/warehouse/warehouses" -AccessToken $accessToken)
if ($wh.Count -eq 0) { throw "No warehouses" }
$warehouseId = $wh[0].id
$centerId = $wh[0].accountingCenterId
Write-Host "Warehouse: $($wh[0].name)"

$products = @(Invoke-ApiJson -Method GET -Path "/api/products" -AccessToken $accessToken)
if ($products.Count -eq 0) { throw "No products - seed required" }
$p = $products[0]
Write-Host "Product: $($p.name) retail=$($p.retailPrice)"

try {
    $shift = Invoke-ApiJson -Method GET -Path "/api/cash/shift/open?accountingCenterId=$centerId" -AccessToken $accessToken
} catch {
    $shiftBody = '{"accountingCenterId":"' + $centerId + '","openingCash":0}'
    $shift = Invoke-ApiJson -Method POST -Path "/api/cash/shift/open" -AccessToken $accessToken -BodyJson $shiftBody
}
Write-Host "Shift: $($shift.id)"

# ensure stock via receipt draft post
$price = ([string]$p.retailPrice).Replace(",", ".")
$cost = ([string]$p.purchasePrice).Replace(",", ".")
$receiptBody = @"
{"type":1,"warehouseId":"$warehouseId","postImmediately":true,"lines":[{"productId":"$($p.id)","quantity":5,"price":$price,"purchasePrice":$cost}]}
"@
try {
    $rc = Invoke-ApiJson -Method POST -Path "/api/documents" -AccessToken $accessToken -BodyJson $receiptBody
    Write-Host "Receipt: $($rc.number)"
} catch {
    Write-Host "Receipt skipped/failed (stock may already exist)"
}

$saleBody = @"
{"type":2,"warehouseId":"$warehouseId","cashShiftId":"$($shift.id)","postImmediately":true,"paidCash":$price,"paymentMethod":1,"lines":[{"productId":"$($p.id)","quantity":1,"price":$price,"purchasePrice":$cost}]}
"@
$sale = Invoke-ApiJson -Method POST -Path "/api/documents" -AccessToken $accessToken -BodyJson $saleBody
Write-Host "Sale posted: $($sale.number) total=$($sale.totalAmount)" -ForegroundColor Green

$day = Invoke-ApiJson -Method GET -Path "/api/reports/day-close" -AccessToken $accessToken
Write-Host "Day-close: sales=$($day.salesCount) sum=$($day.salesSum)" -ForegroundColor Green

$bc = Invoke-ApiJson -Method POST -Path "/api/products/generate-barcode" -AccessToken $accessToken -BodyJson '{"prefix":"200"}'
Write-Host "EAN-13: $($bc.barcode) valid=$($bc.valid)"

Write-Host "SMOKE PASSED" -ForegroundColor Green
