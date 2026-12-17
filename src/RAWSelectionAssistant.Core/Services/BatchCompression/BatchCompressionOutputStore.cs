using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Utilities;
namespace RAWSelectionAssistant.Core.Services.BatchCompression;

public sealed record BatchCompressedFile(int Sequence,string SourcePath,string OutputPath,long Bytes,string Sha256)
{
    public string? SourceSha256 { get; init; }
    public long? SourceBytes { get; init; }
    public bool HasBoundSource => SourceBytes is > 0 && SourceSha256 is { Length: 64 } hash && hash.All(char.IsAsciiHexDigit);
    internal void ValidateSource()
    {
        if ((SourceSha256 is not null || SourceBytes is not null) && !HasBoundSource)
            throw new InvalidDataException("压缩前的文件身份不完整。");
    }
}
public sealed record BatchCompressedOutputs(Guid TaskId,Guid? ProjectId,IReadOnlyList<BatchCompressedFile> Files);

// Machine paths stay in DPAPI-protected local receipts, never in the delivery archive.
public sealed class BatchCompressionOutputStore(string? directory=null)
{
    private static readonly byte[] Entropy=SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("GuangJing.CompressedOutputs.v1"));
    private string Root=>directory??Path.Combine(AppDataPaths.DataDirectory,"BatchCompressionOutputs");
    public async Task SaveAsync(BatchCompressedOutputs value,CancellationToken token=default)
    {
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("Protected output receipts require Windows.");
        Directory.CreateDirectory(Root);var path=Path.Combine(Root,$"{value.TaskId:N}.bin");var temp=path+"."+Guid.NewGuid().ToString("N");
        var bytes=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(value),Entropy,DataProtectionScope.CurrentUser);
        try{await File.WriteAllBytesAsync(temp,bytes,token);token.ThrowIfCancellationRequested();File.Move(temp,path,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public async Task<BatchCompressedOutputs?> LoadAsync(Guid task,CancellationToken token=default)
    {
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("Protected output receipts require Windows.");
        var path=Path.Combine(Root,$"{task:N}.bin");if(!File.Exists(path))return null;
        var bytes=ProtectedData.Unprotect(await File.ReadAllBytesAsync(path,token),Entropy,DataProtectionScope.CurrentUser);
        var value=JsonSerializer.Deserialize<BatchCompressedOutputs>(bytes)??throw new InvalidDataException("压缩结果清单为空。");
        if(value.TaskId!=task || value.Files.Select(f=>f.Sequence).Distinct().Count()!=value.Files.Count)throw new InvalidDataException("压缩结果身份不一致。");
        foreach (var file in value.Files) file.ValidateSource();
        return value;
    }
    public static async Task<BatchCompressedOutputs> CaptureAsync(Guid task,Guid? project,IReadOnlyList<BatchCompressionItemResult> rows,CancellationToken token)
    {
        var files=new List<BatchCompressedFile>();
        foreach(var row in rows.Where(r=>r.State==BatchCompressionItemState.Completed && r.DestinationPath is not null))
        {
            await using var file=new FileStream(row.DestinationPath!,FileMode.Open,FileAccess.Read,FileShare.Read,262144,FileOptions.Asynchronous|FileOptions.SequentialScan);
            if(file.Length!=row.BytesWritten)throw new InvalidDataException("压缩输出已变化，请重新核对。");
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file,token).ConfigureAwait(false));
            if (row.PublishedSha256 is not null && !string.Equals(row.PublishedSha256,hash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("压缩结果已被替换，未登记到交付批次。");
            if (row.SourceSha256 is not null && row.PublishedSha256 is null)
                throw new InvalidDataException("压缩任务缺少发布摘要。");
            var receipt = new BatchCompressedFile(row.Sequence,row.SourcePath,row.DestinationPath!,file.Length,hash)
                { SourceSha256 = row.SourceSha256, SourceBytes = row.SourceBytes };
            receipt.ValidateSource();
            files.Add(receipt);
        }
        return new(task,project,files);
    }
}
