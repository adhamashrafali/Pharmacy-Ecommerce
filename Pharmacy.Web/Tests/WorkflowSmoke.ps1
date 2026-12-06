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
 $r=Post '/Store/Update' @{id=1;quantity=0}
 foreach($path in @('/Store','/Checkout/Prescription','/Checkout/RequestProduct','/Account/Request')){
  $p=Get $path;Check ($p.StatusCode -eq 200) "Navigate $path";Check ($p.Content.Contains('/Checkout/Prescription') -and $p.Content.Contains('/Checkout/RequestProduct')) 'All workflow navigation links present'
 }
 foreach($path in @('/Checkout/Prescription','/Checkout/RequestProduct')){
  $p=Get $path;Check ($p.Content.Contains('data-address-selector="AddressId"')) 'Shared checkout map';Check (-not $p.Content.Contains('data-directions')) 'No customer directions';Check ($p.Content.Contains('name="Images"') -and $p.Content.Contains('multiple')) 'Multiple image picker';Check ($p.Content.Contains('data-image-previews')) 'Preview removal UI hook';Check ($p.Content.Contains('returnUrl=')) 'Add address return route'
 }
 $r=Submit '/Checkout/Prescription';Check ($r.Content.Contains('validation-summary-errors')) 'Prescription requires image'
 $r=Submit '/Checkout/RequestProduct';Check ($r.Content.Contains('validation-summary-errors')) 'Manual needs text or image'
 $r=Submit '/Checkout/Prescription' '' $files 'Replace' 'WELCOME10';$rx=OrderId $r
 Check ($r.Content.Contains('Pending pharmacist calculation')) 'Prescription total pending';Check ([regex]::Matches($r.Content,'class="attachment-preview"').Count -eq 2) 'Both prescription images rendered'
 $rxImage=[System.Net.WebUtility]::HtmlDecode([regex]::Match($r.Content,'src="(/OrderImages/Prescription[^"]+)"').Groups[1].Value)
 Check ((Get $rxImage).StatusCode -eq 200) 'Owner can view prescription bytes'
 $r=Submit '/Checkout/RequestProduct' '' $files;$manualImage=OrderId $r
 Check ($r.Content.Contains('/OrderImages/Request?') -and -not $r.Content.Contains('/OrderImages/Prescription?')) 'Manual images use separate relationship'
 $r=Submit '/Checkout/RequestProduct' 'Text-only request';$manualText=OrderId $r;Check ($r.Content.Contains('Text-only request')) 'Text-only request accepted'
 $r=Submit '/Checkout/RequestProduct' 'Text and image' $files;$manualBoth=OrderId $r;Check ($r.Content.Contains('Text and image')) 'Text plus images accepted'
 $r=Post '/Store/Add' @{id=1;quantity=2};$r=Post '/Store/Add' @{id=2;quantity=1}
 $normalIds=@{}
 foreach($policy in @('Remove','Replace','Cancel')){
  if($policy -ne 'Remove'){$r=Post '/Store/Add' @{id=1;quantity=2};$r=Post '/Store/Add' @{id=2;quantity=1}}
  $r=Submit '/Checkout' '' $null $policy;$normalIds[$policy]=OrderId $r
 }
 SignIn 'admin';$admin=$session
 $r=Post '/Admin/Dashboard/Product' @{Id=1;NameAr='Panadol';NameEn='Panadol Advance';CategoryIds=1;BrandId=1;Price=50;MaxOrderQuantity=10;IsActive='true';IsAvailable='false'};Check ($r.StatusCode -eq 200) 'Admin marks product unavailable'
 SignIn 'pharmacist';$pharmacist=$session
 $p=Get "/Pharmacist/Dashboard/Review/$rx";Check ($p.Content.Contains('one.png') -and $p.Content.Contains('two.png')) 'Pharmacist sees prescription images'
 $rxLines=@{'Lines[0].ProductId'=2;'Lines[0].Quantity'=2}
 $r=Review $rx 'calculate' $rxLines;Check ($r.Content.Contains('260.00 EGP')) 'Prescription calculation includes coupon and delivery'
 $session=$customer;Check ((Get "/Account/Order/$rx").Content.Contains('Pending pharmacist calculation')) 'Calculate preview does not approve or lock'
 $session=$pharmacist;$r=Review $rx 'approve' $rxLines;Check ($r.Content.Contains('Preparing') -and $r.Content.Contains('260.00 EGP')) 'Prescription approved without customer confirmation'
 $r=Review $rx 'approve' $rxLines;Check ($r.StatusCode -eq 400) 'Approved order cannot be edited'
 $r=Review $manualImage 'approve' @{'Lines[0].ProductId'=5;'Lines[0].Quantity'=2};Check ($r.Content.Contains('Approved') -and $r.Content.Contains('120.00 EGP')) 'Manual request links approval and order total'
 $r=Post '/Pharmacist/Dashboard/Reject' @{Id=$manualText;Reason='Unable to identify requested item'};Check ($r.Content.Contains('Rejected') -and $r.Content.Contains('Cancelled')) 'Request rejection also cancels parent order'
 $normalLines=@{'Lines[0].OriginalProductId'=1;'Lines[0].ProductId'=1;'Lines[0].Quantity'=2;'Lines[1].OriginalProductId'=2;'Lines[1].ProductId'=2;'Lines[1].Quantity'=1}
 $r=Review $normalIds['Remove'] 'approve' $normalLines;Check ($r.Content.Contains('150.00 EGP') -and $r.Content.Contains('Preparing')) 'Remove unavailable item and recalculate'
 $bad=$normalLines.Clone();$bad['Lines[1].ProductId']=5
 $r=Review $normalIds['Replace'] 'calculate' $bad;Check (-not $r.Content.Contains('validation-summary-errors')) 'Available normal line may select another product'
 $bad=$normalLines.Clone();$bad['Lines[2].OriginalProductId']=5;$bad['Lines[2].ProductId']=5;$bad['Lines[2].Quantity']=1
 $r=Review $normalIds['Replace'] 'approve' $bad;Check ($r.Content.Contains('validation-summary-errors')) 'Reject forged source IDs'
 $replacement=$normalLines.Clone();$replacement['Lines[0].ProductId']=5;$replacement['Lines[0].ReplacementReason']='Pharmacist selected alternative for demo'
 $r=Review $normalIds['Replace'] 'approve' $replacement;Check ($r.Content.Contains('240.00 EGP')) 'Replace alternative priced correctly'
 $r=Review $normalIds['Cancel'] 'approve' $normalLines;Check ($r.Content.Contains('Cancelled') -and $r.Content.Contains('unavailable-product policy')) 'Cancel policy cancels entire order'
 $session=$customer;$r=Post '/Account/Cancel' @{id=$rx};Check ($r.StatusCode -eq 400) 'Customer cannot cancel after preparation'
 $r=Post '/Account/Cancel' @{id=$manualBoth};Check ($r.Content.Contains('Cancelled')) 'Customer can cancel pending manual order'
 $session=$admin
 $r=Post '/Admin/Dashboard/Product' @{Id=2;NameAr='Vitamin C';NameEn='Vitamin C 1000 mg';CategoryIds=2;BrandId=2;Price=200;MaxOrderQuantity=10;IsActive='true';IsAvailable='true'}
 $session=$customer;Check ((Get "/Account/Order/$rx").Content.Contains('260.00 EGP')) 'Preparation locks prices against catalog edits'
 $session=$admin;$r=Post '/Admin/Dashboard/Cancel' @{Id=$rx;Reason=''};Check ($r.StatusCode -eq 400) 'Admin cancellation requires reason'
 $r=Post '/Admin/Dashboard/Cancel' @{Id=$rx;Reason='Delivery cannot be completed'};Check ($r.Content.Contains('Cancelled') -and $r.Content.Contains('Delivery cannot be completed')) 'Admin reason retained'
 $r=Post '/Admin/Dashboard/Product' @{Id=1;NameAr='Panadol';NameEn='Panadol Advance';CategoryIds=1;BrandId=1;Price=50;MaxOrderQuantity=10;IsActive='true';IsAvailable='true'}
 $r=Post '/Admin/Dashboard/Product' @{Id=2;NameAr='Vitamin C';NameEn='Vitamin C 1000 mg';CategoryIds=2;BrandId=2;Price=120;MaxOrderQuantity=10;IsActive='true';IsAvailable='true'}
 $session=New-Object Microsoft.PowerShell.Commands.WebRequestSession
 Check ((Get $rxImage).BaseResponse.RequestMessage.RequestUri.AbsolutePath -eq '/Auth/Login') 'Anonymous image access challenged'
 Write-Output "PASS: $checks ordering workflow, navigation, pricing, policies and image assertions."
} finally {Remove-Item -LiteralPath (Join-Path $temp 'one.png');Remove-Item -LiteralPath (Join-Path $temp 'two.png');Remove-Item -LiteralPath $temp}

