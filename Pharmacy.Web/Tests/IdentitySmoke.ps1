param([string]$BaseUrl='http://localhost:5088')
$ErrorActionPreference='Stop'
$checks=0
$session=New-Object Microsoft.PowerShell.Commands.WebRequestSession
function Check($ok,$message){if(-not $ok){throw $message};$script:checks++}
function Get($path){Invoke-WebRequest ($BaseUrl+$path) -WebSession $script:session -SkipHttpErrorCheck}
function Post($path,$data,$source='/'){
 $page=Get $source
 $token=[regex]::Match($page.Content,'name="__RequestVerificationToken"[^>]*value="([^"]+)"').Groups[1].Value
 Check ($token.Length -gt 0) "No CSRF token at $source"
 $data['__RequestVerificationToken']=[System.Net.WebUtility]::HtmlDecode($token)
 Invoke-WebRequest ($BaseUrl+$path) -Method Post -Body $data -WebSession $script:session -SkipHttpErrorCheck
}
function Login($email,$password='Demo-Pharma!2026') {Post '/Auth/Login' @{Email=$email;Password=$password} '/Auth/Login'}
function PathOf($r){$r.BaseResponse.RequestMessage.RequestUri.AbsolutePath}
foreach($route in @('/','/Store','/Auth/Login','/Auth/Register','/Auth/ForgotPassword','/Auth/ResetPassword')){Check ((Get $route).StatusCode -eq 200) "Public route failed: $route"}
Check ((PathOf (Get '/Admin/Dashboard')) -eq '/Auth/Login') 'Anonymous admin access must challenge'
Check ((Get '/Workspace?role=Admin').StatusCode -eq 404) 'Legacy workspace must not bypass authorization'
$r=Login 'customer@demo.local';Check ((PathOf $r) -eq '/Account') 'Customer landing'
$customer=$session
foreach($route in @('/Account','/Account/Addresses','/Account/Address/1','/Account/Order/1001','/Account/Requests','/Auth/ChangePassword','/Auth/PhoneVerification')){Check ((Get $route).StatusCode -eq 200) "Customer route failed: $route"}
Check ((Get '/Admin/Dashboard').StatusCode -eq 403) 'Customer cannot access admin'
Check ((Get '/Driver/Dashboard').StatusCode -eq 403) 'Customer cannot access driver'
$r=Post '/Store/Add' @{id=1;quantity=2};Check ($r.StatusCode -eq 200) 'Customer cart add'
Check ((Get '/Checkout').Content.Contains('data-delivery-map')) 'Checkout retains map'
$r=Post '/Auth/SendPhoneCode' @{}
$code=[regex]::Match($r.Content,'<bdi>(\d{6})</bdi>').Groups[1].Value
Check ($code.Length -eq 6) 'Development phone outbox'
$r=Post '/Auth/PhoneVerification' @{Code=$code};Check ($r.StatusCode -eq 200) 'Phone verification'
$session=New-Object Microsoft.PowerShell.Commands.WebRequestSession
$r=Login 'pharmacist@demo.local';Check ((PathOf $r) -eq '/Pharmacist/Dashboard') 'Pharmacist landing'
Check ((Get '/Admin/Users').StatusCode -eq 403) 'Pharmacist cannot manage staff'
$r=Post '/Pharmacist/Dashboard/Review' @{id=1001;role='Admin';command='approve';CustomerConsentConfirmed='true';ZoneId=1;'Lines[0].OriginalProductId'=1;'Lines[0].ProductId'=1;'Lines[0].Quantity'=2;'Lines[1].OriginalProductId'=2;'Lines[1].ProductId'=2;'Lines[1].Quantity'=1};Check ($r.StatusCode -eq 200) 'Pharmacist advances fixed stage despite posted role'
Check ((Get '/Pharmacist/Dashboard/Order/1001').Content.Contains('order-progress')) 'Pharmacist order detail'
$session=New-Object Microsoft.PowerShell.Commands.WebRequestSession
$r=Login 'admin@demo.local';Check ((PathOf $r) -eq '/Admin/Dashboard') 'Admin landing'
$admin=$session
foreach($route in @('/Admin/Dashboard/Products','/Admin/Dashboard/Product/1','/Admin/Dashboard/Manage?section=Coupons','/Admin/Users?role=Customer','/Admin/Users?role=Pharmacist','/Admin/Users?role=Driver','/Admin/Users/Create','/Admin/Users/Details/10000000-0000-0000-0000-000000000001','/Admin/Users/Edit/10000000-0000-0000-0000-000000000001')){Check ((Get $route).StatusCode -eq 200) "Admin page failed: $route"}
$r=Post '/Delivery/Assign' @{id=1001;role='Driver';driverId='10000000-0000-0000-0000-000000000004'};Check ($r.StatusCode -eq 200) 'Admin assigns fixed driver stage'
$r=Post '/Admin/Users/Create' @{FirstName='Test';LastName='Staff';Email='invalid@demo.local';PhoneNumber='01000000001';Password='Test-Password!2026';ConfirmPassword='Test-Password!2026';Role='Admin'}
Check ($r.Content.Contains('validation-summary-errors')) 'Cannot create privileged Admin using staff form'
$email='driver-'+[guid]::NewGuid().ToString('N')+'@demo.local'
$r=Post '/Admin/Users/Create' @{FirstName='Test';LastName='Driver';Email=$email;PhoneNumber='01000000001';Password='Test-Password!2026';ConfirmPassword='Test-Password!2026';Role='Driver'}
$newId=(PathOf $r).Split('/')[-1];Check ([guid]::TryParse($newId,[ref]([guid]::Empty))) 'Staff uses Guid ID'
$session=New-Object Microsoft.PowerShell.Commands.WebRequestSession
$r=Login $email 'Test-Password!2026';Check ((PathOf $r) -eq '/Driver/Dashboard') 'New driver login'
$newDriver=$session
Check ((Get '/Driver/Dashboard/Order/1001').StatusCode -eq 404) 'Driver cannot view another driver assignment'
$r=Post '/Delivery/Complete' @{id=1001;confirmed='true'};Check ($r.StatusCode -eq 404) 'Driver cannot complete another assignment'
$session=$admin
$r=Post '/Admin/Users/SetActive' @{id=$newId;active='false'};Check ($r.StatusCode -eq 200) 'Deactivate account'
$session=$newDriver
Check ((PathOf (Get '/Driver/Dashboard')) -eq '/Auth/Login') 'Deactivation revokes existing cookie'
$r=Login $email 'Test-Password!2026';Check ($r.Content.Contains('validation-summary-errors')) 'Inactive account cannot login'
$session=New-Object Microsoft.PowerShell.Commands.WebRequestSession
$r=Login 'driver@demo.local'
$r=Get '/Driver/Dashboard/Order/1001';Check ($r.Content.Contains('data-directions')) 'Assigned driver retains directions'
$r=Post '/Delivery/Complete' @{id=1001;confirmed='true'};Check ($r.StatusCode -eq 200) 'Driver completes delivery'
Check ((Get '/Admin/Dashboard').StatusCode -eq 403) 'Driver cannot access admin'
$session=$customer
Check ((Get '/Account/Order/1001').Content.Contains('order-progress')) 'Customer sees shared order workflow'
$session=New-Object Microsoft.PowerShell.Commands.WebRequestSession
$email='customer-'+[guid]::NewGuid().ToString('N')+'@demo.local'
$r=Post '/Auth/Register' @{FirstName='New';LastName='Customer';Email=$email;PhoneNumber='01000000002';Password='Test-Password!2026';ConfirmPassword='Test-Password!2026';Role='Admin'} '/Auth/Register'
Check ((PathOf $r) -eq '/Auth/Login') 'Public registration succeeds'
$r=Login $email 'Test-Password!2026';Check ((PathOf $r) -eq '/Account') 'Public role injection ignored'
Check ((Get '/Admin/Dashboard').StatusCode -eq 403) 'Registered user is only Customer'
Check ((Get '/Account/Order/1001').StatusCode -eq 404) 'Customer ownership enforced'
Check ((Get '/Account/Address/1').StatusCode -eq 404) 'Address ownership enforced'
Check (-not (Get '/Store/Cart').Content.Contains('cart-line"')) 'Customer baskets isolated'
$r=Post '/Auth/ChangePassword' @{CurrentPassword='Test-Password!2026';Password='Changed-Password!2026';ConfirmPassword='Changed-Password!2026'}
Check ((PathOf $r) -eq '/Auth/Login') 'Password change revokes login'
$r=Login $email 'Changed-Password!2026';Check ((PathOf $r) -eq '/Account') 'Changed password works'
$r=Post '/Auth/Logout' @{};Check ((PathOf (Get '/Account')) -eq '/Auth/Login') 'Logout clears authentication'
$r=Post '/Auth/ForgotPassword' @{Email=$email} '/Auth/ForgotPassword'
$link=[System.Net.WebUtility]::HtmlDecode([regex]::Match($r.Content,'href="([^"]*ResetPassword[^"]*)"').Groups[1].Value)
Check ($link.Length -gt 0) 'Development reset outbox'
$reset=Get $link
$id=[regex]::Match($reset.Content,'name="UserId"[^>]*value="([^"]+)"').Groups[1].Value
$token=[regex]::Match($reset.Content,'name="Token"[^>]*value="([^"]+)"').Groups[1].Value
$r=Post '/Auth/ResetPassword' @{UserId=$id;Token=$token;Password='Reset-Password!2026';ConfirmPassword='Reset-Password!2026'} $link
Check ((PathOf $r) -eq '/Auth/Login') 'Reset password succeeds'
$r=Post '/Auth/ResetPassword' @{UserId=$id;Token=$token;Password='Again-Password!2026';ConfirmPassword='Again-Password!2026'} $link
Check ($r.Content.Contains('validation-summary-errors')) 'Reset token cannot be replayed'
$r=Login $email 'Reset-Password!2026';Check ((PathOf $r) -eq '/Account') 'Reset password login'
$r=Invoke-WebRequest ($BaseUrl+'/Auth/Logout') -Method Post -WebSession $session -SkipHttpErrorCheck
Check ($r.StatusCode -eq 400) 'Logout requires CSRF token'
Write-Output "PASS: $checks role, account, authorization, ownership, map and security assertions."

