using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Projects;
using System.Security.Cryptography;
var fixture=JsonDocument.Parse(File.ReadAllText(args[0])).RootElement;var size=fixture.GetProperty("size");var w=size[0].GetInt32();var h=size[1].GetInt32();var m=JsonSerializer.Deserialize<StudioLocalMask>(fixture.GetProperty("mask"))!.Freeze();var core=typeof(StudioLocalMask).Assembly.Location;using var fs=File.OpenRead(core);Console.WriteLine(Convert.ToHexString(SHA256.HashData(fs)));var sample=m.Compile((double)w/h);using var f=new BinaryWriter(File.Create(args[1]));for(int y=0;y<h;y++)for(int x=0;x<w;x++)f.Write((float)sample((x+0.5)/w,(y+0.5)/h));
