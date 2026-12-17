using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RAWSelectionAssistant.Core.Utilities;
namespace RAWSelectionAssistant.Core.Services.BatchCompression;

public sealed record PhotographyDeliveryEntry(int Sequence, string EntryName, string? SourceSha256, long? SourceBytes,
    string CompressedSha256, long CompressedBytes);
public sealed record PhotographyDeliveryBatch(Guid Id,Guid? ProjectId,Guid CompressionTaskId,DateTimeOffset CreatedUtc,
    string Directory,string ZipPath,string? MailDraftPath,int Count,long ZipBytes,string ZipSha256,string MailStatus)
{
    public IReadOnlyList<PhotographyDeliveryEntry> Entries { get; init; } = [];
}
public sealed class PhotographyDeliveryService(string? historyDirectory=null)
{
    public const long MaximumDraftBytes=20L*1024*1024;
    public async Task<PhotographyDeliveryBatch> CreateAsync(BatchCompressedOutputs source,string parent,string subject,CancellationToken token=default)
    {
        if(source.TaskId==Guid.Empty || source.Files.Count==0 || source.Files.Select(x=>x.Sequence).Distinct().Count()!=source.Files.Count || source.Files.Select(x=>Path.GetFullPath(x.OutputPath)).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=source.Files.Count ||
            !Path.IsPathFullyQualified(parent)||!Directory.Exists(parent))throw new InvalidDataException("请选择已核验的压缩结果和交付目录。");
        RejectLinks(parent);var id=Guid.NewGuid();var root=Path.Combine(Path.GetFullPath(parent),"GuangJing-Delivery-"+id.ToString("N"));
        Directory.CreateDirectory(root);var zip=Path.Combine(root,"photos.zip");var pending=zip+".tmp";var inputs=new List<FileStream>();
        try
        {
            foreach(var item in source.Files.OrderBy(x=>x.Sequence))
            {
                item.ValidateSource();
                RejectLinks(item.OutputPath);var f=new FileStream(item.OutputPath,FileMode.Open,FileAccess.Read,FileShare.Read,262144,FileOptions.Asynchronous|FileOptions.SequentialScan);inputs.Add(f);
                if(f.Length!=item.Bytes || !string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(f,token)),item.Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("压缩文件已变化，未打包其他文件。");f.Position=0;
            }
            var ordered=source.Files.OrderBy(x=>x.Sequence).ToArray();
            using(var output=new FileStream(pending,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            {
                using(var archive=new ZipArchive(output,ZipArchiveMode.Create,true))
                {
                    for(var i=0;i<ordered.Length;i++){var entry=archive.CreateEntry($"{i+1:0000}.jpg",CompressionLevel.NoCompression);entry.LastWriteTime=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);await using var data=entry.Open();await inputs[i].CopyToAsync(data,262144,token);}
                }
                output.Flush(true);
            }
            using(var archive=ZipFile.OpenRead(pending))
            {
                if(archive.Entries.Count!=ordered.Length)throw new InvalidDataException("交付压缩包不完整。");
                for(var i=0;i<ordered.Length;i++){var entry=archive.Entries[i];await using var data=entry.Open();if(entry.FullName!=$"{i+1:0000}.jpg"||entry.Length!=ordered[i].Bytes||!string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(data,token)),ordered[i].Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("交付压缩包校验失败。");}
            }
            token.ThrowIfCancellationRequested();File.Move(pending,zip,false);string hash;
            await using(var stream=File.OpenRead(zip))hash=Convert.ToHexString(await SHA256.HashDataAsync(stream,token)).ToLowerInvariant();
            var bytes=new FileInfo(zip).Length;var draft=Path.Combine(root,"delivery.eml");var estimated=4*((bytes+2)/3)+2*((bytes+56)/57)+4096;
            var status=estimated<=MaximumDraftBytes?"DraftOnly":"AttachmentTooLarge";
            if(status=="DraftOnly")
            {
                await using var output=new FileStream(draft,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                await using var text=new StreamWriter(output,new UTF8Encoding(false));text.NewLine="\r\n";var boundary="GuangJing_"+id.ToString("N");
                var safeSubject=Convert.ToBase64String(Encoding.UTF8.GetBytes(subject.Replace("\r"," ").Replace("\n"," ")));
                await text.WriteAsync($"X-Unsent: 1\r\nSubject: =?UTF-8?B?{safeSubject}?=\r\nMIME-Version: 1.0\r\nContent-Type: multipart/mixed; boundary=\"{boundary}\"\r\n\r\n--{boundary}\r\nContent-Type: text/plain; charset=UTF-8\r\nContent-Transfer-Encoding: base64\r\n\r\n{Convert.ToBase64String(Encoding.UTF8.GetBytes("请先确认收件人与附件，再手动发送。"))}\r\n--{boundary}\r\nContent-Type: application/zip\r\nContent-Disposition: attachment; filename=\"photos.zip\"\r\nContent-Transfer-Encoding: base64\r\n\r\n");
                await using var input=File.OpenRead(zip);var block=new byte[57];int n;
                while((n=await input.ReadAtLeastAsync(block,57,false,token))>0)await text.WriteLineAsync(Convert.ToBase64String(block,0,n));
                await text.WriteAsync($"--{boundary}--\r\n");await text.FlushAsync(token);
            }
            var result=new PhotographyDeliveryBatch(id,source.ProjectId,source.TaskId,DateTimeOffset.UtcNow,root,zip,status=="DraftOnly"?draft:null,ordered.Length,bytes,hash,status)
            {
                Entries = ordered.Select((file, i) => new PhotographyDeliveryEntry(file.Sequence, $"{i+1:0000}.jpg",
                    file.SourceSha256, file.SourceBytes, file.Sha256, file.Bytes)).ToArray()
            };
            var receipt=JsonSerializer.SerializeToUtf8Bytes(result,new JsonSerializerOptions{WriteIndented=true});await File.WriteAllBytesAsync(Path.Combine(root,"delivery.json"),receipt,token);
            var history=historyDirectory??Path.Combine(AppDataPaths.DataDirectory,"DeliveryBatches");Directory.CreateDirectory(history);
            await using(var f=new FileStream(Path.Combine(history,$"{id:N}.json"),FileMode.CreateNew,FileAccess.Write,FileShare.None)){await f.WriteAsync(receipt,token);f.Flush(true);}
            return result;
        }
        finally{foreach(var f in inputs)f.Dispose();if(File.Exists(pending))File.Delete(pending);}
    }
    private static void RejectLinks(string path)
    {
        for(var p=Path.GetFullPath(path);!string.IsNullOrEmpty(p);p=Path.GetDirectoryName(p))
            if(File.Exists(p)||Directory.Exists(p))if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("交付不接受链接目标，请选择真实本地目录。");
    }
}
