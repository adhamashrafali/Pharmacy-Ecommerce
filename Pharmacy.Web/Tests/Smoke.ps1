param([string]$BaseUrl='http://localhost:5088')
$ErrorActionPreference='Stop'
$session=New-Object Microsoft.PowerShell.Commands.WebRequestSession
$checks=0
function Check($condition,$message){if(-not $condition){throw $message};$script:checks++}
function Get-Page($path){Invoke-WebRequest ($BaseUrl+$path) -WebSession $script:session -SkipHttpErrorCheck}
function Post-Form($path,$data,$source='/'){
 $page=Get-Page $source
 $token=[regex]::Match($page.Content,'name="__RequestVerificationToken"[^>]*value="([^"]+)"').Groups[1].Value
 Check ($token.Length -gt 0) "Missing antiforgery token: $source"
 $data['__RequestVerificationToken']=[System.Net.WebUtility]::HtmlDecode($token)
 Invoke-WebRequest ($BaseUrl+$path) -Method Post -Body $data -WebSession $script:session -SkipHttpErrorCheck
}
$email='shopper-'+[guid]::NewGuid().ToString('N')+'@demo.local'
$r=Post-Form '/Auth/Register' @{FirstName='Test';LastName='Customer';Email=$email;PhoneNumber='01000000000';Password='Customer-Test!2026';ConfirmPassword='Customer-Test!2026'} '/Auth/Register'
$r=Post-Form '/Auth/Login' @{Email=$email;Password='Customer-Test!2026'} '/Auth/Login'
$r=Post-Form '/Store/Language' @{language='en';returnUrl='/Store'}
Check ($r.Content.Contains('dir="ltr"')) 'English LTR'
foreach($path in @('/','/Store','/Store?page=2','/Store?category=2&sort=price&available=true','/Store/Details/1','/Store/Cart','/Store/Wishlist','/Account','/Account/Addresses','/Account/Address','/Account/Orders','/Account/Requests','/Account/Request')){Check ((Get-Page $path).StatusCode -eq 200) "Route failed: $path"}
$r=Post-Form '/Account/Address' @{Label='Test home';Governorate='Cairo';City='Cairo';Street='Demo street';BuildingNumber='12';ZoneId=1;Latitude='30.123456';Longitude='31.234567';IsDefault='true'}
$addressId=[regex]::Match($r.Content,'/Account/Address/(\d+)').Groups[1].Value
Check ($addressId.Length -gt 0) 'Created address link'
$r=Get-Page "/Account/Address/$addressId"
$inputs=[regex]::Matches($r.Content,'<input[^>]*name="(?:Latitude|Longitude)"[^>]*>')
Check ($inputs.Count -eq 2) 'Both map coordinates submitted'
foreach($inputTag in $inputs){Check ($inputTag.Value.Contains('type="hidden"')) 'Hidden GPS inputs'}
Check (-not $r.Content.Contains('data-directions')) 'No customer directions button'
$r=Post-Form '/Account/Address' @{Id=$addressId;Label='Invalid';Governorate='Cairo';City='Cairo';Street='Demo';BuildingNumber='12';ZoneId=1;Latitude='91';Longitude='31'}
Check ($r.Content.Contains('validation-summary-errors')) 'Reject invalid coordinates'
$r=Post-Form '/Store/Add' @{id=1;quantity=2}
Check ($r.Content.Contains('100.00 EGP')) 'Catalog price times quantity'
$r=Post-Form '/Store/Add' @{id=9;quantity=1};Check ($r.StatusCode -eq 400) 'Unavailable product rejected'
$r=Post-Form '/Store/Update' @{id=1;quantity=-1};Check ($r.StatusCode -eq 400) 'Negative quantity rejected'
$r=Post-Form '/Store/Wish' @{id=2};Check ($r.Content.Contains('Vitamin C 1000 mg')) 'Wishlist saved'
$r=Post-Form '/Store/Wish' @{id=2};Check ($r.Content.Contains('A little list of things you love')) 'Wishlist removal'
$manual=Get-Page '/Checkout/RequestProduct'
$manualKey=[regex]::Match($manual.Content,'name="Key"[^>]*value="([^"]+)"').Groups[1].Value
$r=Post-Form '/Checkout/RequestProduct' @{Key=$manualKey;Description='Owned product request';ShippingName='Test';ShippingPhone='01000000000';AddressId=$addressId;UnavailablePolicy='Replace'};Check ($r.Content.Contains('Owned product request')) 'Product request saved with parent order' 
$checkout=Get-Page '/Checkout'
Check ($checkout.Content.Contains('data-address-selector="AddressId"')) 'Checkout map preview'
$key=[regex]::Match($checkout.Content,'name="Key"[^>]*value="([^"]+)"').Groups[1].Value
$r=Post-Form '/Checkout' @{Key=$key;ShippingName='Test';ShippingPhone='01000000000';AddressId=$addressId;UnavailablePolicy='999'} '/Store/Cart'
Check ($r.Content.Contains('validation-summary-errors')) 'Reject unknown policy enum'
$r=Post-Form '/Checkout' @{Key=$key;ShippingName='Test';ShippingPhone='01000000000';AddressId=$addressId;UnavailablePolicy='Replace';Coupon='WELCOME10'} '/Store/Cart'
Check ($r.Content.Contains('120.00 EGP')) 'Coupon total 100 + 30 - 10'
$orderId=[regex]::Match($r.Content,'#PC-(\d+)').Groups[1].Value
Check ($orderId.Length -gt 0) 'Order created'
Check ($r.Content.Contains('data-latitude="30.123456"')) 'Order location snapshot'
Check (-not $r.Content.Contains('data-directions')) 'Customer order has no directions'
$r=Post-Form '/Account/Address' @{Id=$addressId;Label='Moved';Governorate='Cairo';City='Cairo';Street='Demo';BuildingNumber='12';ZoneId=1;Latitude='30.5';Longitude='31.5'}
Check ((Get-Page "/Account/Order/$orderId").Content.Contains('data-latitude="30.123456"')) 'Address edit does not change snapshot'
Check ((Get-Page '/Store/Cart').Content.Contains('Your next little act of care starts here')) 'Checkout clears cart'
$r=Post-Form '/Account/Cancel' @{id=$orderId};Check ($r.Content.Contains('Cancelled')) 'Customer can cancel pending order'
$r=Post-Form '/Store/Language' @{language='ar';returnUrl='/'};Check ($r.Content.Contains('dir="rtl"')) 'Arabic RTL'
Write-Output "PASS: $checks customer storefront, map, validation, coupon and checkout assertions."
