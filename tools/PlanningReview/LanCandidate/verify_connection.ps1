#requires -Version 5.1
[CmdletBinding()]param()
$ErrorActionPreference='Stop'
$entry=Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $PSScriptRoot '入口.json')|ConvertFrom-Json
$uri=[uri]$entry.memberBaseUrl
$room=([guid]$entry.roomId).ToString('N')
if($entry.purpose -ne 'guangjing-planning-candidate-member-entry' -or $uri.Scheme -cne 'https' -or $uri.UserInfo -or $uri.Query -or $uri.Fragment -or $uri.AbsolutePath -cne "/r/$room/workbench.html"){throw '入口格式或房间不符，未执行'}
$ip=[Net.IPAddress]::Parse($uri.Host)
if([Net.IPAddress]::IsLoopback($ip) -or $ip.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork){throw '此入口不是公司局域网IPv4，未执行'}
$leaf=Join-Path $PSScriptRoot '策划服务-公开证书.cer'
if((Get-FileHash -LiteralPath $leaf -Algorithm SHA256).Hash -cne $entry.certificateSha256){throw '公开证书与入口清单不符，未执行'}
if(-not ('PlanningLanMemberProbe' -as [type])){
Add-Type -TypeDefinition @'
using System;using System.Linq;using System.Net.Sockets;using System.Net.Security;using System.Security.Cryptography;using System.Security.Cryptography.X509Certificates;
public sealed class PlanningLanMemberProbe {
 public bool Tcp;public bool CertificatePresented;public bool NameMatch;public bool DefaultTls;public string Chain;public string SslPolicy;public string ObservedSHA256;public string Error;
 public static PlanningLanMemberProbe Probe(string host,int port){var r=new PlanningLanMemberProbe();try{using(var t=new TcpClient()){if(!t.ConnectAsync(host,port).Wait(6000)){r.Error="TCP timeout";return r;}r.Tcp=true;t.ReceiveTimeout=6000;t.SendTimeout=6000;using(var ssl=new SslStream(t.GetStream(),false,delegate(object sender,X509Certificate cert,X509Chain chain,SslPolicyErrors errors){r.CertificatePresented=cert!=null;r.SslPolicy=errors.ToString();r.NameMatch=cert!=null&&(errors&SslPolicyErrors.RemoteCertificateNameMismatch)==0;if(cert!=null){using(var hash=SHA256.Create()){r.ObservedSHA256=BitConverter.ToString(hash.ComputeHash(cert.GetRawCertData())).Replace("-","");}}r.Chain=chain==null?"Unavailable":string.Join(",",chain.ChainStatus.Select(x=>x.Status.ToString()).ToArray());return errors==SslPolicyErrors.None;})){ssl.ReadTimeout=6000;ssl.WriteTimeout=6000;ssl.AuthenticateAsClient(host);r.DefaultTls=ssl.IsAuthenticated;}}}catch(Exception e){r.Error=e.GetBaseException().GetType().Name;}return r;}
}
'@
}
$r=[PlanningLanMemberProbe]::Probe($uri.DnsSafeHost,$uri.Port)
$curl=Get-Command curl.exe -ErrorAction SilentlyContinue
$http='未运行';$exitCode=$null
if($curl){$http=(& $curl.Source --noproxy '*' --connect-timeout 5 --max-time 8 -s -o NUL -w '%{http_code}' -- $uri.AbsoluteUri);$exitCode=$LASTEXITCODE}
[pscustomobject]@{'TCP可达'=$r.Tcp;'已收到服务证书'=$r.CertificatePresented;'证书名匹配'=$(if($r.CertificatePresented){$r.NameMatch}else{'未测'});'系统默认证书策略'=$r.SslPolicy;'证书链状态'=$r.Chain;'默认TLS通过'=$r.DefaultTls;'证书公开指纹一致'=($r.ObservedSHA256 -ceq $entry.certificateSha256);'观察到的公开指纹'=$r.ObservedSHA256;'HTTP'=$http;'curl退出码'=$exitCode}
if(!$r.Tcp){exit 2};if(!$r.DefaultTls){exit 3};if($r.ObservedSHA256 -cne $entry.certificateSha256){exit 4};if(!$curl -or $exitCode -ne 0 -or $http -ne '200'){exit 5};exit 0
