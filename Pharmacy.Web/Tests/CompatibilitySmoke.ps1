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
   foreach($key in $data.Keys){if($key -in @('Images','ImageUpload')){foreach($file in @($data[$key])){$part=[System.Net.Http.ByteArrayContent]::new([IO.File]::ReadAllBytes($file.FullName));$part.Headers.ContentType=[System.Net.Http.Headers.MediaTypeHeaderValue]::new('image/png');$form.Add($part,$key,$file.Name)}}else{$form.Add([System.Net.Http.StringContent]::new([string]$data[$key]),$key)}}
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

SignIn 'customer';$customer=$session
$r=Post '/Account/Address' @{Label='No pin';Governorate='Cairo';City='Cairo';Street='Demo';BuildingNumber='1';ZoneId=1}
Check ($r.Content.Contains('validation-summary-errors') -and $r.Content.Contains('Select your delivery location')) 'Missing coordinates rejected server-side'
$r=Post '/Account/Address' @{Label='Invalid length';Governorate='Cairo';City='Cairo';Street='Demo';BuildingNumber='1';ZoneId=1;Latitude=30;Longitude=31;District=('x'*101)}
Check ($r.Content.Contains('validation-summary-errors')) 'District schema length enforced'
$id=OrderId (Submit '/Checkout/RequestProduct' 'Compatibility consent test')
SignIn 'admin';$admin=$session
$r=Post '/Admin/Dashboard/SaveBrand' @{Name='';IsActive='true'}
Check ($r.StatusCode -eq 200 -and $r.Content.Contains('validation-summary-errors')) 'Blank brand returns validation rather than server error'
$r=Post '/Admin/Dashboard/SaveCoupon' @{Code='';Value=5;DiscountType='Fixed'}
Check ($r.StatusCode -eq 200 -and $r.Content.Contains('validation-summary-errors')) 'Blank coupon returns validation rather than server error'
$data=@{Id=$id;command='save';ZoneId=1;'Lines[0].ProductId'=4;'Lines[0].Quantity'=101}
$r=Post '/Admin/Dashboard/Review' $data
Check ($r.Content.Contains('Obtain customer consent')) 'Unrequested additions require consent'
$data.CustomerConsentConfirmed='true'
$r=Post '/Admin/Dashboard/Review' $data
Check (-not $r.Content.Contains('validation-summary-errors')) 'Null maximum permits quantity above 99'
$session=$customer;Check ((Get "/Account/Order/$id").Content.Contains('18210.00 EGP')) 'Unlimited quantity saved and visible to customer';$session=$admin
$temp=Join-Path ([IO.Path]::GetTempPath()) ('pharma-product-'+[guid]::NewGuid().ToString('N')+'.png')
[IO.File]::WriteAllBytes($temp,[Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jp1sAAAAASUVORK5CYII='))
try {
 $data=@{NameAr='Compatibility product';NameEn='Compatibility product';Price=11;'CategoryIds[0]'=1;'CategoryIds[1]'=2;IsAvailable='true';IsActive='true';ImageUpload=(Get-Item $temp)}
 $r=Post '/Admin/Dashboard/Product' $data '/' $true
 Check (-not $r.Content.Contains('validation-summary-errors')) 'Create multi-category product with single image and nullable brand/max'
 $catalog=Get '/Store?q=Compatibility%20product'
 $productId=[regex]::Match($catalog.Content,'/Store/Details/(\d+)').Groups[1].Value
 Check ($productId.Length -gt 0) 'Created product navigable'
 $p=Get "/Admin/Dashboard/Product/$productId"
 Check ($p.Content.Contains('value="1" selected="selected"') -and $p.Content.Contains('value="2" selected="selected"')) 'Multiple categories persist'
 $detail=Get "/Store/Details/$productId"
 $url=[System.Net.WebUtility]::HtmlDecode([regex]::Match($detail.Content,'src="(/ProductImages/Image[^"]+)"').Groups[1].Value)
 Check ($url -match 'imageId=\d+$') 'Persisted image URL uses long identifier'
 Check ((Get $url).StatusCode -eq 200) 'Single catalog image serves bytes'
 Check ((Get "/Store?category=1&q=Compatibility%20product").Content.Contains("/Store/Details/$productId")) 'First category filter matches'
 Check ((Get "/Store?category=2&q=Compatibility%20product").Content.Contains("/Store/Details/$productId")) 'Second category filter matches'
 $data.Id=$productId;$r=Post '/Admin/Dashboard/Product' $data '/' $true
 Check ((Get $url).StatusCode -eq 404) 'Replacing image removes old image access'
 $data.Remove('ImageUpload');$data.RemoveImage='true';$r=Post '/Admin/Dashboard/Product' $data
 Check (-not (Get "/Store/Details/$productId").Content.Contains('/ProductImages/Image?')) 'Removing image restores illustration'
 $r=Post '/Admin/Dashboard/SaveBrand' @{Name='Compatibility Brand';IsActive='true'}
 Check ($r.Content.Contains('Compatibility Brand')) 'Single-name brand save'
 $r=Post '/Admin/Dashboard/SaveCoupon' @{Code='COMPAT5';Description='Compatibility coupon';DiscountType='Fixed';Value=5;MinimumSubtotal=0;IsActive='true'}
 Check ($r.Content.Contains('COMPAT5')) 'Typed coupon management save'
} finally {Remove-Item -LiteralPath $temp}
Write-Output "PASS: $checks compatibility assertions (coordinates, consent, nullable limits, categories, images, reference forms)."

