#requires -Version 7.5
[CmdletBinding()]param([Parameter(Mandatory)][string]$Delivery,[ValidateSet('Status','Start','Stop','OpenOwner','OpenMember','OpenOwnerBound')][string]$Action='Status')
$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath $Delivery).FullName
$private=Join-Path $root 'qa-private'
$config=Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $private 'lan-private.json')|ConvertFrom-Json
function Within([string]$Path,[string]$Parent){$full=[IO.Path]::GetFullPath($Path);$base=[IO.Path]::GetFullPath($Parent).TrimEnd('\','/')+[IO.Path]::DirectorySeparatorChar;return $full.StartsWith($base,[StringComparison]::OrdinalIgnoreCase)}
if($config.purpose -ne 'planning-field-laptop-lan-candidate' -or !(Within $config.service $root) -or !(Within $config.data $private) -or !(Within $config.controlSecretFile $private)){throw 'Unrecognized isolated candidate configuration'}
$endpoint=[uri]$config.publicBase
$control=[uri]$config.localBase
if($endpoint.Scheme -cne 'https' -or $control.Scheme -cne 'https' -or $control.Host -cne '127.0.0.1' -or $control.Port -ne $config.port -or $endpoint.Port -ne $config.port -or $endpoint.Host -ne $config.lan){throw 'Candidate origins do not match configured binds'}
if(!(Get-NetIPAddress -AddressFamily IPv4 -IPAddress $config.lan -ErrorAction SilentlyContinue|Where-Object AddressState -eq Preferred)){throw 'Approved candidate LAN address is not currently assigned'}
if(-not ('PlanningApprovedLeafProbe' -as [type])){
Add-Type -TypeDefinition @'
using System;using System.Net;using System.Net.Http;using System.Net.Security;using System.Security.Cryptography;
public static class PlanningApprovedLeafProbe {
 public static HttpClient Create(string pin){var handler=new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false};handler.ServerCertificateCustomValidationCallback=(r,c,_,errors)=>c!=null && (errors&SslPolicyErrors.RemoteCertificateNameMismatch)==0 && DateTime.UtcNow>=c.NotBefore.ToUniversalTime() && DateTime.UtcNow<=c.NotAfter.ToUniversalTime() && String.Equals(pin,c.GetCertHashString(HashAlgorithmName.SHA256),StringComparison.OrdinalIgnoreCase);return new HttpClient(handler){Timeout=TimeSpan.FromSeconds(4)};}
}
'@
}
$client=[PlanningApprovedLeafProbe]::Create($config.certificateSha256)
try{
 function Probe(){ $value=$client.GetStringAsync($config.localBase+'/health').GetAwaiter().GetResult()|ConvertFrom-Json;if($value.mode -ne 'planning-share-candidate' -or $value.destinationId -ne $config.destinationId){throw 'Port is occupied by a different service'};return $value }
 function SavedProcess(){
  if(!(Test-Path -LiteralPath (Join-Path $private 'listener.json'))){return $null}
  $saved=Get-Content -Raw -LiteralPath (Join-Path $private 'listener.json')|ConvertFrom-Json
  $proc=Get-CimInstance Win32_Process -Filter "ProcessId = $($saved.pid)" -ErrorAction SilentlyContinue
  if(!$proc){return $null}
  if($proc.ExecutablePath -ne $config.dotnet -or $proc.CreationDate.ToUniversalTime().Ticks -ne [long]$saved.creationUtcTicks -or !$proc.CommandLine.Contains($config.service) -or !$proc.CommandLine.Contains($config.data)){throw 'Recorded process identity changed; nothing was stopped'}
  return $proc
 }
 $owned=SavedProcess
 if($Action -eq 'Stop'){
  if(!$owned){Write-Output 'Candidate is already stopped.';return}
  $null=Probe
  Stop-Process -Id $owned.ProcessId -ErrorAction Stop
  $wait=Get-Process -Id $owned.ProcessId -ErrorAction SilentlyContinue;if($wait -and !$wait.WaitForExit(8000)){throw 'Owned candidate did not exit'}
  Write-Output 'Stopped only this isolated LAN candidate.';return
 }
 if(!$owned -and $Action -ne 'Status'){
  if(Get-NetTCPConnection -State Listen -LocalPort $config.port -ErrorAction SilentlyContinue){throw 'Candidate port is occupied; no process was stopped'}
  $args=@($config.arguments|ForEach-Object {'"'+($_ -replace '"','\"')+'"'}) -join ' '
  $env:DOTNET_ROOT=Split-Path -Parent $config.dotnet
  $env:DOTNET_ROOT_X64=$env:DOTNET_ROOT
  $tag=[DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfff')
  $p=Start-Process -FilePath $config.dotnet -ArgumentList $args -WorkingDirectory (Split-Path -Parent $config.service) -WindowStyle Hidden -RedirectStandardOutput (Join-Path $private ($tag+'.out')) -RedirectStandardError (Join-Path $private ($tag+'.err')) -PassThru
  $proc=Get-CimInstance Win32_Process -Filter "ProcessId = $($p.Id)"
  @{pid=$p.Id;creationUtcTicks=$proc.CreationDate.ToUniversalTime().Ticks;purpose=$config.purpose}|ConvertTo-Json|Set-Content -Encoding utf8 -LiteralPath (Join-Path $private 'listener.json')
  $owned=$proc
  $ready=$false;for($i=0;$i -lt 30;$i++){try{$null=Probe;$ready=$true;break}catch{if($p.HasExited){throw 'Candidate exited during startup'};Start-Sleep -Milliseconds 180}}
  if(!$ready){throw 'Candidate health check timed out'}
 }
 if(!$owned){Write-Output 'Candidate stopped; no unrelated process was opened.';return}
 $null=Probe
 $listeners=@(Get-NetTCPConnection -State Listen -LocalPort $config.port)
 if($listeners.Count -ne 2 -or @($listeners|Where-Object OwningProcess -ne $owned.ProcessId).Count -or $config.lan -notin $listeners.LocalAddress -or '127.0.0.1' -notin $listeners.LocalAddress){throw 'Unexpected listener set'}
 if($Action -eq 'Status' -or $Action -eq 'Start'){Write-Output 'PASS: isolated candidate health, process identity and loopback/LAN binds match.';return}
 $body=$config.identity|ConvertTo-Json -Compress
 $request=[Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Post,$config.localBase+'/api/share/status')
 $request.Headers.Authorization=[Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer',([IO.File]::ReadAllText($config.controlSecretFile).Trim()))
 $request.Content=[Net.Http.StringContent]::new($body,[Text.Encoding]::UTF8,'application/json')
 try{$response=$client.SendAsync($request).GetAwaiter().GetResult();if(!$response.IsSuccessStatusCode){throw 'Candidate publication lookup failed'};$receipt=$response.Content.ReadAsStringAsync().GetAwaiter().GetResult()|ConvertFrom-Json}finally{$request.Dispose()}
 if($receipt.state -ne 'ready' -or $receipt.destinationId -ne $config.destinationId -or $receipt.projectId -ne $config.identity.projectId -or $receipt.documentId -ne $config.identity.documentId -or $receipt.publicationId -ne $config.room){throw 'Candidate project/document/room mismatch'}
 $isOwner=$Action -in 'OpenOwner','OpenOwnerBound'
 $target=if($isOwner){$receipt.ownerUrl}else{$receipt.memberUrl}
 $uri=[uri]$target;$wantHost=if($isOwner){'127.0.0.1'}else{$config.lan}
 if($uri.Scheme -cne 'https' -or $uri.Host -cne $wantHost -or $uri.Port -ne $config.port -or $uri.AbsolutePath -cne ('/r/'+([guid]$config.room).ToString('N')+'/workbench.html') -or $uri.Query){throw 'Candidate role entry mismatch'}
 if($Action -eq 'OpenOwnerBound'){
  if([string]::IsNullOrWhiteSpace($config.ownerSpki) -or [Convert]::FromBase64String($config.ownerSpki).Length -ne 32){throw 'Missing the approved owner-only certificate binding'}
  $browser='C:/Program Files/Google/Chrome/Application/chrome.exe'
  if(!(Test-Path -LiteralPath $browser)){throw 'Owner candidate Chrome is not installed'}
  $profile=Join-Path $private 'owner-chrome-candidate-bound'
  $browserArgs='--user-data-dir="{0}" --no-first-run --no-default-browser-check --no-proxy-server --ignore-certificate-errors-spki-list="{1}" --new-window "{2}"' -f $profile,$config.ownerSpki,$target
 }else{
  $browser='C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'
  if(!(Test-Path -LiteralPath $browser)){throw 'Ordinary Edge is not installed'}
  $profile=Join-Path $private $(if($isOwner){'owner-edge-default'}else{'member-edge-default'})
  $browserArgs='--user-data-dir="{0}" --no-first-run --no-default-browser-check --no-proxy-server --new-window "{1}"' -f $profile,$target
 }
 $null=Start-Process -FilePath $browser -ArgumentList $browserArgs -WindowStyle Hidden -PassThru
 Write-Output $(if($Action -eq 'OpenOwnerBound'){'Opened the A-only isolated owner candidate with the approved precise certificate binding.'}else{'Opened the isolated candidate in ordinary Edge with default certificate validation.'})
}finally{$client.Dispose()}
