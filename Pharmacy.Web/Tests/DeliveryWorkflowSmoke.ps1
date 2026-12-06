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
SignIn 'customer';$customer=$session
$ids=@()
1..12|ForEach-Object{$ids+=OrderId (Submit '/Checkout/RequestProduct' 'Delivery workflow demonstration')}
SignIn 'admin';$admin=$session
SignIn 'pharmacist';$pharmacist=$session
SignIn 'driver';$driver=$session
$driverId='10000000-0000-0000-0000-000000000004'
$session=$customer
$unassigned=OrderId (Submit '/Checkout/RequestProduct' 'Unassigned order access test')
$i=0
foreach($assignRole in @('Admin','Pharmacist')){
 foreach($completeRole in @('Admin','Pharmacist','Driver')){
 foreach($outcome in @('Delivered','Returned')){
  $id=$ids[$i++]
  $session=$customer
  $r=Post '/Delivery/Assign' @{id=$id;driverId=$driverId}
  Check ($r.BaseResponse.RequestMessage.RequestUri.AbsolutePath -eq '/Auth/AccessDenied') 'Customer cannot assign'
  $session=if($assignRole -eq 'Admin'){$admin}else{$pharmacist}
  $r=Post '/Delivery/Assign' @{id=$id;driverId=$driverId};Check ($r.StatusCode -eq 400) 'Pending order cannot dispatch'
  $r=Post "/$assignRole/Dashboard/Review" @{Id=$id;command='approve';ZoneId=1;CustomerConsentConfirmed='true';'Lines[0].ProductId'=2;'Lines[0].Quantity'=1}
  Check ($r.Content.Contains('Preparing')) "$assignRole approves"
  $r=Post '/Delivery/Assign' @{id=$id;driverId='10000000-0000-0000-0000-000000000001'};Check ($r.StatusCode -eq 400) 'Customer Guid cannot be assigned as driver'
  $p=Get "/$assignRole/Dashboard/Order/$id"
  Check ($p.Content.Contains('data-driver-search')) "$assignRole searchable dropdown"
  $r=Post '/Delivery/Assign' @{id=$id;driverId=$driverId}
  Check ($r.Content.Contains('Out for delivery') -and $r.Content.Contains('Driver Demo')) "$assignRole assignment sets driver and status"
  $session=$driver
  $p=Get '/Driver/Dashboard'
  Check ($p.Content.Contains("#PC-$id") -and $p.Content.Contains('data-directions') -and $p.Content.Contains('Mark as Delivered')) 'Driver sees assigned order map and controls'
  $p=Get "/Driver/Dashboard/Order/$id"
  Check ($p.Content.Contains('data-delivery-confirm') -and $p.Content.Contains('value="Returned"')) 'Confirmation and Returned action'
  $session=$customer;Check ((Get "/Account/Order/$id").Content.Contains('Out for delivery')) 'Customer sees dispatch'
  $session=switch($completeRole){'Admin'{$admin};'Pharmacist'{$pharmacist};'Driver'{$driver}}
  $r=Post '/Delivery/Complete' @{id=$id};Check ($r.StatusCode -eq 400) 'Missing confirmation rejected'
  $r=Post '/Delivery/Complete' @{id=$id;confirmed='true';outcome=$outcome};Check ($r.Content.Contains($outcome)) "$completeRole completes $outcome"
  $r=Post '/Delivery/Complete' @{id=$id;confirmed='true'};Check ($r.StatusCode -eq 400) 'Final status cannot change'
  foreach($role in @('Admin','Pharmacist','Driver','Customer')){
   $session=switch($role){'Admin'{$admin};'Pharmacist'{$pharmacist};'Driver'{$driver};'Customer'{$customer}}
   $path=if($role -eq 'Customer'){"/Account/Order/$id"}else{"/$role/Dashboard/Order/$id"}
   Check ((Get $path).Content.Contains($outcome)) "$role sees shared $outcome"
  }
  $session=$admin
  Check (-not (Get "/Admin/Dashboard/Order/$id").Content.Contains('name="Reason"')) 'No cancellation form in final state'
  $r=Post '/Delivery/Assign' @{id=$id;driverId=$driverId};Check ($r.StatusCode -eq 400) 'Final order cannot be assigned'
 }
 }
}
$session=$admin
Check ((Get '/Admin/Dashboard').Content.Contains('Completed sales')) 'Dashboard uses completed sales'
$session=$driver
$r=Post '/Delivery/Assign' @{id=$ids[0];driverId=$driverId};Check ($r.BaseResponse.RequestMessage.RequestUri.AbsolutePath -eq '/Auth/AccessDenied') 'Driver cannot assign'
Check ((Get "/Driver/Dashboard/Order/$unassigned").StatusCode -eq 404) 'Driver cannot read unassigned order'
$r=Post '/Delivery/Complete' @{id=$unassigned;confirmed='true'};Check ($r.StatusCode -eq 404) 'Driver cannot complete unassigned order'
$session=$customer
$id=OrderId (Submit '/Checkout/RequestProduct' 'Inactive driver validation')
$session=$admin
$r=Post '/Admin/Dashboard/Review' @{Id=$id;command='approve';ZoneId=1;CustomerConsentConfirmed='true';'Lines[0].ProductId'=2;'Lines[0].Quantity'=1}
$r=Post '/Admin/Users/SetActive' @{id=$driverId;active='false'}
try {
 $r=Post '/Delivery/Assign' @{id=$id;driverId=$driverId};Check ($r.StatusCode -eq 400) 'Inactive driver rejected'
 $p=Get "/Admin/Dashboard/Order/$id";Check (-not $p.Content.Contains('<option value="'+$driverId+'"')) 'Inactive driver excluded from dropdown'
} finally {$r=Post '/Admin/Users/SetActive' @{id=$driverId;active='true'}}
$r=Post '/Admin/Dashboard/Cancel' @{Id=$id;Reason='Delivery test cancellation'}
$r=Post '/Delivery/Assign' @{id=$id;driverId=$driverId};Check ($r.StatusCode -eq 400) 'Cancelled cannot be assigned'
$r=Post '/Delivery/Complete' @{id=$id;confirmed='true'};Check ($r.StatusCode -eq 400) 'Cancelled cannot be delivered'
Write-Output "PASS: $checks assignment/completion assertions across Admin, Pharmacist and Driver."

