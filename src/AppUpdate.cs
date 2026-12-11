using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal sealed class AvailableUpdate {
    internal Version Version;
    internal string Tag, InstallerUrl, Sha256;
    internal long Size;
    internal byte[] ManifestBytes, SignatureBytes;
}

// The release API locates an update; the embedded key authorizes its exact bytes.
// This class never launches software, changes fan state, or modifies installed files.
internal static class AppUpdate {
    const string Repository = "https://github.com/HanChangHun/surface-fan-control";
    const string ReleaseApi = "https://api.github.com/repos/HanChangHun/surface-fan-control/releases?per_page=30";
    const int MetadataLimit = 65536;
    const long InstallerLimit = 100L * 1024 * 1024;
    internal static string UpdatesRoot { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Surface Fan", "Updates"); } }

    [DataContract] sealed class Manifest {
        [DataMember(Name="version",IsRequired=true)] public string Version;
        [DataMember(Name="url",IsRequired=true)] public string Url;
        [DataMember(Name="sha256",IsRequired=true)] public string Sha256;
        [DataMember(Name="size",IsRequired=true)] public long Size;
    }
    [DataContract] sealed class Asset {
        [DataMember(Name="name")] public string Name { get; set; }
        [DataMember(Name="browser_download_url")] public string Url { get; set; }
        [DataMember(Name="size")] public long Size { get; set; }
    }
    [DataContract] sealed class Release {
        [DataMember(Name="tag_name")] public string Tag;
        [DataMember(Name="html_url")] public string Url;
        [DataMember(Name="draft")] public bool Draft;
        [DataMember(Name="prerelease")] public bool Prerelease;
        [DataMember(Name="assets")] public Asset[] Assets { get; set; }
    }
    static Version ParseVersion(string value) {
        Version parsed;
        if(value==null||!Regex.IsMatch(value,@"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z",RegexOptions.CultureInvariant)||!Version.TryParse(value,out parsed))
            throw new InvalidDataException("업데이트 버전 형식이 올바르지 않습니다.");
        return parsed;
    }
    static T Deserialize<T>(byte[] bytes) {
        using(var input=new MemoryStream(bytes,false)) return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(input);
    }
    static byte[] Serialize<T>(T value) {
        using(var output=new MemoryStream()){new DataContractJsonSerializer(typeof(T)).WriteObject(output,value);return output.ToArray();}
    }
    static bool SafeHttps(Uri uri) { return uri!=null&&uri.IsAbsoluteUri&&uri.Scheme==Uri.UriSchemeHttps&&uri.IsDefaultPort&&uri.UserInfo.Length==0&&uri.Fragment.Length==0; }
    static bool ExactUrl(string value,string expected) {
        Uri uri;return Uri.TryCreate(value,UriKind.Absolute,out uri)&&SafeHttps(uri)&&String.Equals(value,expected,StringComparison.Ordinal);
    }
    static string DownloadPrefix(string tag) { return Repository+"/releases/download/"+tag+"/"; }
    static Release SelectRelease(byte[] bytes) {
        Release selected=null;Version highest=null;
        var releases=Deserialize<Release[]>(bytes);
        if(releases==null)return null;
        foreach(var release in releases){
            if(release==null||release.Draft||release.Prerelease||release.Tag==null||!release.Tag.StartsWith("v",StringComparison.Ordinal))continue;
            Version version;try{version=ParseVersion(release.Tag.Substring(1));}catch(InvalidDataException){continue;}
            if(!ExactUrl(release.Url,Repository+"/releases/tag/"+release.Tag))continue;
            if(highest==null||version>highest){selected=release;highest=version;}
        }
        return selected;
    }
    static string MetadataAsset(Release release,string name) {
        Asset match=null;
        foreach(var asset in release.Assets??new Asset[0])if(asset!=null&&asset.Name==name){if(match!=null)throw new InvalidDataException("중복된 업데이트 파일입니다.");match=asset;}
        if(match==null||match.Size<1||match.Size>MetadataLimit||!ExactUrl(match.Url,DownloadPrefix(release.Tag)+name))
            throw new InvalidDataException("서명된 업데이트 정보를 찾지 못했습니다.");
        return match.Url;
    }
    internal static Task<AvailableUpdate> CheckAsync(CancellationToken cancellation) {
        return Task.Run(delegate{
            var bytes=ReadUrl(ReleaseApi,1048576,false,cancellation);
            var release=SelectRelease(bytes);
            var current=typeof(AppUpdate).Assembly.GetName().Version;
            if(release==null||ParseVersion(release.Tag.Substring(1))<=new Version(current.Major,current.Minor,Math.Max(0,current.Build)))return null;
            var manifest=ReadUrl(MetadataAsset(release,"update.json"),MetadataLimit,true,cancellation);
            var signature=ReadUrl(MetadataAsset(release,"update.sig"),MetadataLimit,true,cancellation);
            var update=ParseAndVerify(manifest,signature);
            if(update.Tag!=release.Tag)throw new InvalidDataException("릴리스와 업데이트 서명의 버전이 다릅니다.");
            return update;
        },cancellation);
    }
    internal static AvailableUpdate ParseAndVerify(byte[] manifest,byte[] signature) { return ParseAndVerify(manifest,signature,UpdateTrust.PublicKeyXml); }
    static AvailableUpdate ParseAndVerify(byte[] manifest,byte[] signature,string publicKey) {
        if(manifest==null||manifest.Length<1||manifest.Length>MetadataLimit||signature==null||signature.Length!=256)
            throw new InvalidDataException("업데이트 서명 정보가 올바르지 않습니다.");
        using(var rsa=new RSACryptoServiceProvider(new CspParameters(24))){
            rsa.PersistKeyInCsp=false;rsa.FromXmlString(publicKey);
            if(rsa.KeySize!=2048||!rsa.VerifyData(manifest,CryptoConfig.MapNameToOID("SHA256"),signature))
                throw new InvalidDataException("업데이트 서명을 확인하지 못했습니다.");
        }
        Manifest data;
        try{data=Deserialize<Manifest>(manifest);}catch(SerializationException){throw new InvalidDataException("업데이트 정보를 읽지 못했습니다.");}
        if(data==null)throw new InvalidDataException("업데이트 정보가 없습니다.");
        Version version=ParseVersion(data.Version);string tag="v"+data.Version;
        if(!ExactUrl(data.Url,DownloadPrefix(tag)+"SurfaceFan-"+data.Version+"-Setup-x64.exe"))throw new InvalidDataException("업데이트 다운로드 주소가 올바르지 않습니다.");
        if(data.Sha256==null||!Regex.IsMatch(data.Sha256,@"\A[0-9a-fA-F]{64}\z",RegexOptions.CultureInvariant)||data.Size<1||data.Size>InstallerLimit)
            throw new InvalidDataException("업데이트 파일 검증 정보가 올바르지 않습니다.");
        return new AvailableUpdate{Version=version,Tag=tag,InstallerUrl=data.Url,Sha256=data.Sha256.ToLowerInvariant(),Size=data.Size,ManifestBytes=(byte[])manifest.Clone(),SignatureBytes=(byte[])signature.Clone()};
    }
    static bool DownloadRedirect(Uri target) {
        if(!SafeHttps(target))return false;
        return target.Host=="release-assets.githubusercontent.com"||target.Host=="objects.githubusercontent.com";
    }
    static byte[] ReadUrl(string url,int limit,bool allowCdn,CancellationToken cancellation) {
        using(var output=new MemoryStream()){Transfer(url,output,limit,-1,allowCdn,null,cancellation);return output.ToArray();}
    }
    static void Transfer(string url,Stream output,long limit,long expected,bool allowCdn,IProgress<int> progress,CancellationToken cancellation) {
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        Uri current=new Uri(url);var elapsed=Stopwatch.StartNew();int lastProgress=-1;
        for(int redirect=0;redirect<5;redirect++){
            cancellation.ThrowIfCancellationRequested();
            var request=(HttpWebRequest)WebRequest.Create(current);
            request.Method="GET";request.AllowAutoRedirect=false;request.Timeout=15000;request.ReadWriteTimeout=15000;request.AutomaticDecompression=DecompressionMethods.None;
            request.UserAgent="SurfaceFan/"+typeof(AppUpdate).Assembly.GetName().Version;request.Accept=current.Host=="api.github.com"?"application/vnd.github+json":"application/octet-stream";
            using(cancellation.Register(delegate{request.Abort();})){
                try{
                    using(var response=(HttpWebResponse)request.GetResponse()){
                        int status=(int)response.StatusCode;
                        if(status==301||status==302||status==303||status==307||status==308){
                            Uri target;if(!allowCdn||!Uri.TryCreate(current,response.Headers["Location"],out target)||!DownloadRedirect(target))throw new InvalidDataException("허용되지 않은 업데이트 리디렉션입니다.");
                            current=target;continue;
                        }
                        if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>limit||(expected>=0&&response.ContentLength>=0&&response.ContentLength!=expected))throw new InvalidDataException("업데이트 파일 크기를 확인하지 못했습니다.");
                        if(progress!=null)progress.Report(0);
                        long total=0;var buffer=new byte[32768];int count;
                        using(var input=response.GetResponseStream())while((count=input.Read(buffer,0,buffer.Length))>0){
                            cancellation.ThrowIfCancellationRequested();if(elapsed.Elapsed>TimeSpan.FromMinutes(3))throw new TimeoutException("업데이트 다운로드 시간이 초과됐습니다.");
                            total+=count;if(total>limit||(expected>=0&&total>expected))throw new InvalidDataException("업데이트 파일이 예상보다 큽니다.");
                            output.Write(buffer,0,count);
                            if(progress!=null&&expected>0){int percent=(int)(total*100/expected);if(percent!=lastProgress){lastProgress=percent;progress.Report(percent);}}
                        }
                        if(expected>=0&&total!=expected)throw new InvalidDataException("업데이트 다운로드가 완전하지 않습니다.");
                        cancellation.ThrowIfCancellationRequested();return;
                    }
                }catch(WebException){cancellation.ThrowIfCancellationRequested();throw;}
            }
        }
        throw new InvalidDataException("업데이트 리디렉션이 너무 많습니다.");
    }
    static DirectorySecurity PrivateDirectorySecurity() {
        var security=new DirectorySecurity();security.SetAccessRuleProtection(true,false);
        using(var identity=WindowsIdentity.GetCurrent()){
            var flags=InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit;
            security.AddAccessRule(new FileSystemAccessRule(identity.User,FileSystemRights.FullControl,flags,PropagationFlags.None,AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null),FileSystemRights.FullControl,flags,PropagationFlags.None,AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null),FileSystemRights.FullControl,flags,PropagationFlags.None,AccessControlType.Allow));
        }
        return security;
    }
    static void NoReparse(string path) { if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("업데이트 경로가 링크를 가리킵니다."); }
    static string ValidateStagePath(string directory) {
        if(String.IsNullOrEmpty(directory)||!Path.IsPathRooted(directory))throw new InvalidDataException("업데이트 경로가 올바르지 않습니다.");
        string path=Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar),root=Path.GetFullPath(UpdatesRoot).TrimEnd(Path.DirectorySeparatorChar);
        Guid id;if(!Guid.TryParseExact(Path.GetFileName(path),"N",out id)||!String.Equals(Path.GetDirectoryName(path),root,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("앱의 업데이트 폴더가 아닙니다.");
        return path;
    }
    static string ValidateStageDirectory(string directory) {
        string path=ValidateStagePath(directory);NoReparse(Path.GetDirectoryName(UpdatesRoot));NoReparse(UpdatesRoot);NoReparse(path);return path;
    }
    static byte[] ReadStageFile(string directory,string name,int limit) {
        string path=Path.Combine(directory,name);NoReparse(path);
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(file.Length<1||file.Length>limit)throw new InvalidDataException("업데이트 정보 파일 크기가 올바르지 않습니다.");
            var result=new byte[(int)file.Length];int read=0,count;
            while(read<result.Length&&(count=file.Read(result,read,result.Length-read))>0)read+=count;
            if(read!=result.Length)throw new EndOfStreamException();return result;
        }
    }
    static void VerifyPayload(Stream stream,AvailableUpdate update) {
        if(stream.Length!=update.Size)throw new InvalidDataException("업데이트 파일 크기가 일치하지 않습니다.");
        stream.Position=0;string actual;using(var sha=SHA256.Create())actual=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        if(!String.Equals(actual,update.Sha256,StringComparison.Ordinal))throw new InvalidDataException("업데이트 파일 체크섬이 일치하지 않습니다.");stream.Position=0;
    }
    internal static AvailableUpdate ReadStagedUpdate(string directory) {
        directory=ValidateStageDirectory(directory);
        return ParseAndVerify(ReadStageFile(directory,"update.json",MetadataLimit),ReadStageFile(directory,"update.sig",MetadataLimit));
    }
    internal static FileStream OpenVerifiedInstaller(string directory) { return OpenVerifiedInstaller(directory,null); }
    internal static FileStream OpenVerifiedInstaller(string directory,Version expectedVersion) {
        directory=ValidateStageDirectory(directory);
        var update=ReadStagedUpdate(directory);
        if(expectedVersion!=null&&update.Version!=expectedVersion)throw new InvalidDataException("선택한 업데이트 버전과 다운로드 파일이 다릅니다.");
        string path=Path.Combine(directory,"setup.exe");NoReparse(path);
        var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        try{VerifyPayload(file,update);return file;}catch{file.Dispose();throw;}
    }
    internal static Task<string> DownloadAsync(AvailableUpdate requested,IProgress<int> progress,CancellationToken cancellation) {
        if(requested==null)throw new ArgumentNullException("requested");
        var update=ParseAndVerify(requested.ManifestBytes,requested.SignatureBytes);
        return Task.Run(delegate{
            cancellation.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.GetDirectoryName(UpdatesRoot));NoReparse(Path.GetDirectoryName(UpdatesRoot));
            Directory.CreateDirectory(UpdatesRoot);NoReparse(UpdatesRoot);
            string directory=Path.Combine(UpdatesRoot,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory,PrivateDirectorySecurity());
            ValidateStageDirectory(directory);
            try{
                File.WriteAllBytes(Path.Combine(directory,"update.json"),update.ManifestBytes);File.WriteAllBytes(Path.Combine(directory,"update.sig"),update.SignatureBytes);
                string partial=Path.Combine(directory,"setup.partial");
                using(var output=new FileStream(partial,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                    Transfer(update.InstallerUrl,output,InstallerLimit,update.Size,true,progress,cancellation);output.Flush();VerifyPayload(output,update);
                }
                cancellation.ThrowIfCancellationRequested();File.Move(partial,Path.Combine(directory,"setup.exe"));
                return directory;
            }catch{
                // Only delete our named staging files, never recursively traverse a path.
                try{ValidateStageDirectory(directory);foreach(string name in new[]{"setup.partial","setup.exe","update.json","update.sig"}){string path=Path.Combine(directory,name);if(File.Exists(path)){NoReparse(path);File.Delete(path);}}Directory.Delete(directory,false);}catch{}
                throw;
            }
        },cancellation);
    }
    internal static string SelfTest() {
        int rejected=0;Action<Action> reject=delegate(Action action){try{action();}catch(InvalidDataException){rejected++;}catch(CryptographicException){rejected++;}catch(SerializationException){rejected++;}};
        byte[] payload=Encoding.UTF8.GetBytes("signed updater test payload");string hash;using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(payload)).Replace("-","").ToLowerInvariant();
        using(var rsa=new RSACryptoServiceProvider(2048,new CspParameters(24))){
            rsa.PersistKeyInCsp=false;string key=rsa.ToXmlString(false);
            Func<Manifest,AvailableUpdate> signed=delegate(Manifest data){byte[] json=Serialize(data);return ParseAndVerify(json,rsa.SignData(json,CryptoConfig.MapNameToOID("SHA256")),key);};
            Func<Manifest> valid=()=>new Manifest{Version="0.11.0",Url=DownloadPrefix("v0.11.0")+"SurfaceFan-0.11.0-Setup-x64.exe",Sha256=hash,Size=payload.Length};
            var update=signed(valid());using(var stream=new MemoryStream(payload,false))VerifyPayload(stream,update);
            byte[] changed=(byte[])update.ManifestBytes.Clone();changed[changed.Length-2]^=1;reject(()=>ParseAndVerify(changed,update.SignatureBytes,key));
            byte[] signature=(byte[])update.SignatureBytes.Clone();signature[0]^=1;reject(()=>ParseAndVerify(update.ManifestBytes,signature,key));
            reject(()=>ParseAndVerify(update.ManifestBytes,new byte[0],key));
            byte[] malformed=Encoding.UTF8.GetBytes("{");reject(()=>ParseAndVerify(malformed,rsa.SignData(malformed,CryptoConfig.MapNameToOID("SHA256")),key));
            var invalid=valid();invalid.Url="https://github.com/other/repository/releases/download/v0.11.0/SurfaceFan-0.11.0-Setup-x64.exe";reject(()=>signed(invalid));
            invalid=valid();invalid.Version="0.12.0";reject(()=>signed(invalid));
            invalid=valid();invalid.Version="01.11.0";reject(()=>signed(invalid));
            invalid=valid();invalid.Sha256="bad";reject(()=>signed(invalid));
            invalid=valid();invalid.Size=InstallerLimit+1;reject(()=>signed(invalid));
            byte[] badPayload=(byte[])payload.Clone();badPayload[0]^=1;reject(()=>{using(var stream=new MemoryStream(badPayload,false))VerifyPayload(stream,update);});
            reject(()=>{using(var stream=new MemoryStream(new byte[1],false))VerifyPayload(stream,update);});
        }
        var releases=new[]{new Release{Tag="v1.0.0",Url=Repository+"/releases/tag/v1.0.0"},new Release{Tag="v9.0.0",Url=Repository+"/releases/tag/v9.0.0",Draft=true},new Release{Tag="v8.0.0",Url=Repository+"/releases/tag/v8.0.0",Prerelease=true},new Release{Tag="v7.0.0",Url="https://github.com/other/repository/releases/tag/v7.0.0"}};
        if(SelectRelease(Serialize(releases)).Tag!="v1.0.0")throw new Exception("Stable update selection failed");
        if(!DownloadRedirect(new Uri("https://release-assets.githubusercontent.com/test?token=sample"))||DownloadRedirect(new Uri("http://release-assets.githubusercontent.com/test"))||DownloadRedirect(new Uri("https://release-assets.githubusercontent.com.evil.test/test")))throw new Exception("Update redirect allowlist failed");
        reject(()=>ValidateStagePath(Path.Combine(UpdatesRoot,"..","outside")));if(rejected!=12)throw new Exception("Updater rejection checks failed: "+rejected);
        return "PASS: stable-only selection, RSA signature and tamper rejection, exact version/repository URL, payload size/hash validation, redirect and staging path restrictions. No network or installation.";
    }
}
