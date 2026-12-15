using System.Security.Cryptography;
using System.Text.Json;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Utilities;
namespace RAWSelectionAssistant.Core.Services.BatchCompression;

public sealed record BatchCompressedFile(int Sequence,string SourcePath,string OutputPath,long Bytes,string Sha256);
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
        return value;
    }
    public static async Task<BatchCompressedOutputs> CaptureAsync(Guid task,Guid? project,IReadOnlyList<BatchCompressionItemResult> rows,CancellationToken token)
    {
        var files=new List<BatchCompressedFile>();
        foreach(var row in rows.Where(r=>r.State==BatchCompressionItemState.Completed && r.DestinationPath is not null))
        {
            await using var file=new FileStream(row.DestinationPath!,FileMode.Open,FileAccess.Read,FileShare.Read,262144,FileOptions.Asynchronous|FileOptions.SequentialScan);
            if(file.Length!=row.BytesWritten)throw new InvalidDataException("压缩输出已变化，请重新核对。");
            files.Add(new(row.Sequence,row.SourcePath,row.DestinationPath!,file.Length,Convert.ToHexString(await SHA256.HashDataAsync(file,token)).ToLowerInvariant()));
        }
        return new(task,project,files);
    }
}
