param([string]$BaseUrl='http://localhost:5088')
$ErrorActionPreference='Stop';$checks=0;$session=New-Object Microsoft.PowerShell.Commands.WebRequestSession
function Check($ok,$msg){if(-not $ok){throw $msg};$script:checks++}
function Get($path){Invoke-WebRequest ($BaseUrl+$path) -WebSession $script:session -SkipHttpErrorCheck}
function Post($path,$data,$source='/',$multipart=$false){
 $p=Get $source;$token=[regex]::Match($p.Content,'name="__RequestVerificationToken"[^>]*value="([^"]+)"').Groups[1].Value
 Check ($token.Length -gt 0) "Missing CSRF $source";$data['__RequestVerificationToken']=[System.Net.WebUtility]::HtmlDecode($token)
 if($multipart){
  $form=[System.Net.Http.MultipartFormDataContent]::new()
  try {
   foreach($key in $data.Keys){if($key -eq 'Images'){foreach($file in @($data[$key])){$part=[System.Net.Http.ByteArrayContent]::new([IO.File]::ReadAllBytes($file.FullName));$part.Headers.ContentType=[System.Net.Http.Headers.MediaTypeHeaderValue]::new('image/png');$form.Add($part,'Images',$file.Name)}}else{$form.Add([System.Net.Http.StringContent]::new([string]$data[$key]),$key)}}
   return Invoke-WebRequest ($BaseUrl+$path) -Method Post -Body $form -WebSession $script:session -SkipHttpErrorCheck
  } finally {$form.Dispose()}
 }
 Invoke-WebRequest ($BaseUrl+$path) -Method Post -Body $data -WebSession $script:session -SkipHttpErrorCheck
}
function SignIn($role){$script:session=New-Object Microsoft.PowerShell.Commands.WebRequestSession;$r=Post '/Auth/Login' @{Email="$role@demo.local";Password='Demo-Pharma!2026'} '/Auth/Login';Check ($r.StatusCode -eq 200) "Login $role";$r=Post '/Store/Language' @{language='en';returnUrl='/'}}
function Key($path){[regex]::Match((Get $path).Content,'name="Key"[^>]*value="([^"]+)"').Groups[1].Value}
function OrderId($r){$id=[regex]::Match($r.Content,'#PC-(\d+)').Groups[1].Value;Check ($id.Length -gt 0) ('Order submission did not return details: '+$r.StatusCode+' '+[System.Net.WebUtility]::HtmlDecode([regex]::Match($r.Content,'<div[^>]*validation-summary-errors[\s\S]*?</div>').Value));return $id}
function Submit($path,$description='',$files=$null,$policy='Replace',$coupon=''){
 $data=@{Key=(Key $path);ShippingName='Workflow test';ShippingPhone='01000000000';AddressId=1;UnavailablePolicy=$policy;Coupon=$coupon;Description=$description}
 if($null -ne $files){$data['Images']=$files;return Post $path $data '/' $true};Post $path $data
}
function Review($id,$command,$lines,$extra=@{}){
 $data=@{Id=$id;command=$command;ZoneId=1;CustomerConsentConfirmed='true'};foreach($k in $lines.Keys){$data[$k]=$lines[$k]};foreach($k in $extra.Keys){$data[$k]=$extra[$k]};Post '/Pharmacist/Dashboard/Review' $data
}
$temp=Join-Path ([System.IO.Path]::GetTempPath()) ('pharma-images-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory -Path $temp | Out-Null
[IO.File]::WriteAllBytes((Join-Path $temp 'one.png'),[Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jp1sAAAAASUVORK5CYII='))
Copy-Item (Join-Path $temp 'one.png') (Join-Path $temp 'two.png')
$files=@((Get-Item (Join-Path $temp 'one.png')),(Get-Item (Join-Path $temp 'two.png')))
try {
 SignIn 'customer';$customer=$session
 $orders=@{}
 foreach($role in @('Admin','Pharmacist')){
  $r=Post '/Store/Add' @{id=1;quantity=1}
  $orders["$role-Normal"]=OrderId (Submit '/Checkout')
  $orders["$role-Prescription"]=OrderId (Submit '/Checkout/Prescription' '' $files)
  $orders["$role-Manual"]=OrderId (Submit '/Checkout/RequestProduct' 'Editor test request' $files)
 }
 foreach($role in @('Admin','Pharmacist')){
  SignIn $role.ToLower();$staff=$session
  foreach($type in @('Normal','Prescription','Manual')){
   $id=$orders["$role-$type"];$path="/$role/Dashboard/Review"
   $p=Get "$path/$id"
   Check ($p.StatusCode -eq 200 -and $p.Content.Contains('data-category-filter') -and $p.Content.Contains('data-brand-filter')) "$role $type editor filters"
   if($type -eq 'Normal'){Check ($p.Content.Contains('value="1" selected="selected"')) 'Normal current customer products'}
   if($type -eq 'Prescription'){Check ($p.Content.Contains('/OrderImages/Prescription?')) 'Prescription alongside editor'}
   if($type -eq 'Manual'){Check ($p.Content.Contains('Editor test request') -and $p.Content.Contains('/OrderImages/Request?')) 'Manual context alongside editor'}
   $data=@{Id=$id;command='save';ZoneId=1;CustomerConsentConfirmed='true';'Lines[0].ProductId'=2;'Lines[0].Quantity'=1;'Lines[1].ProductId'=5;'Lines[1].Quantity'=1;'Lines[2].ProductId'=5;'Lines[2].Quantity'=1}
   $r=Post $path $data
   Check ($r.StatusCode -eq 200 -and -not $r.Content.Contains('validation-summary-errors')) "$role $type save new products"
   $p=Get "$path/$id"
   Check ([regex]::Matches($p.Content,'value="5" selected="selected"').Count -eq 1) "$role $type duplicate merged"
   Check ($p.Content.Contains('value="2" class="form-control"')) "$role $type merged quantity persisted"
   $session=$customer;$p=Get "/Account/Order/$id";Check ($p.Content.Contains('240.00 EGP')) "$role $type customer updated total"
   $session=$staff
   $data=@{Id=$id;command='save';ZoneId=1;CustomerConsentConfirmed='true';'Lines[0].OriginalProductId'=2;'Lines[0].ProductId'=2;'Lines[0].Quantity'=3}
   $r=Post $path $data;Check (-not $r.Content.Contains('validation-summary-errors')) "$role $type edit quantity and remove product"
   $p=Get "$path/$id";Check (-not $p.Content.Contains('value="5" selected="selected"')) "$role $type removed product stays removed"
   $session=$customer;Check ((Get "/Account/Order/$id").Content.Contains('390.00 EGP')) "$role $type revised total";$session=$staff
   $data.command='quote';$data['Lines[0].Quantity']=99;$data['Lines[0].ProductId']=1
   $r=Post $path $data;$quote=$r.Content|ConvertFrom-Json;Check ($quote.errors.Count -gt 0) "$role $type max quantity validation"
   $data['Lines[0].Quantity']=2;$data['Lines[0].ProductId']=2;$r=Post $path $data;$quote=$r.Content|ConvertFrom-Json
   Check ($quote.total -eq 270 -and $quote.errors.Count -eq 0) "$role $type live quote"
   $empty=@{Id=$id;command='approve';ZoneId=1;CustomerConsentConfirmed='true'}
   $r=Post $path $empty;Check ($r.Content.Contains('Cannot approve an empty order')) "$role $type empty approval blocked"
   $data.command='approve';$r=Post $path $data;Check ($r.Content.Contains('Preparing')) "$role $type approve"
   $data.command='save';$r=Post $path $data;Check ($r.StatusCode -eq 400) "$role $type locked after preparation"
  }
 }
 Write-Output "PASS: $checks shared editor assertions for both roles and all order types."
} finally {Remove-Item -LiteralPath (Join-Path $temp 'one.png');Remove-Item -LiteralPath (Join-Path $temp 'two.png');Remove-Item -LiteralPath $temp}
