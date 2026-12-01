using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;

namespace RunnerReborn.Tests;

public class SettingsBoundaryTests
{
    private sealed class ReportedLengthStream : MemoryStream
    {
        private readonly long _length;
        private readonly int _chunk;
        internal ReportedLengthStream(byte[] data,long length,int chunk=2):base(data)
        { _length=length;_chunk=chunk; }
        public override long Length=>_length;
        public override int Read(Span<byte> buffer)=>base.Read(buffer[..Math.Min(buffer.Length,_chunk)]);
        public override int Read(byte[] buffer,int offset,int count)=>base.Read(buffer,offset,Math.Min(count,_chunk));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    public void BoundedReaderHandlesPartialReadsWithoutTruncatingUnicode(int chunk)
    {
        const string json="""[{"Shortcut":"t","Path":"工具😀.exe"}]""";
        byte[] data=Encoding.UTF8.GetBytes(json);
        using var stream=new ReportedLengthStream(data,data.Length,chunk);
        Assert.Equal(json,SettingsMigration.ReadText(stream));
        Assert.True(stream.CanRead);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(8388609)]
    [InlineData(long.MaxValue)]
    public void InvalidReportedLengthIsRejectedBeforeAllocationOrReading(long length)
    {
        using var stream=new ReportedLengthStream(Array.Empty<byte>(),length);
        Assert.Throws<InvalidDataException>(()=>SettingsMigration.ReadText(stream));
        Assert.Equal(0L,stream.Position);
    }

    [Fact] public void TruncatedStreamDoesNotReturnPartialConfiguration()
    {
        using var stream=new ReportedLengthStream(Encoding.UTF8.GetBytes("[]"),3);
        Assert.Throws<EndOfStreamException>(()=>SettingsMigration.ReadText(stream));
    }

    [Fact] public void GrowingStreamCannotReturnOnlyOriginalPrefix()
    {
        using var stream=new ReportedLengthStream(Encoding.UTF8.GetBytes("[] "),2);
        Assert.Throws<InvalidDataException>(()=>SettingsMigration.ReadText(stream));
    }

    [Theory]
    [InlineData("EFBBBF")]
    [InlineData("FFFE")]
    [InlineData("FEFF")]
    [InlineData("FFFE0000")]
    [InlineData("0000FEFF")]
    [InlineData("")]
    public void EmptyAndBomOnlyInputDecodeWithoutInventingJson(string hex)
    {
        using var stream=new MemoryStream(Convert.FromHexString(hex));
        Assert.Equal("",SettingsMigration.ReadText(stream));
        Assert.ThrowsAny<JsonException>(()=>SettingsMigration.Parse(""));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("42")]
    [InlineData("\"text\"")]
    [InlineData("{}")]
    [InlineData("{\"Commands\":null}")]
    [InlineData("{\"Commands\":{}}")]
    [InlineData("{\"Commands\":[],\"COMMANDS\":[]}")]
    public void ImportRejectsNonArrayOrAmbiguousContainers(string json)
        => Assert.Throws<InvalidDataException>(()=>SettingsMigration.ParseForImport(json));

    [Theory]
    [InlineData("{\"Shortcut\":\"bad\",\"Path\":\"\\uD800\"}")]
    [InlineData("{\"Shortcut\":\"bad\",\"Path\":\"\\uDC00\"}")]
    [InlineData("{\"Shortcut\":\"bad\",\"Path\":false}")]
    [InlineData("{\"Shortcut\":\"bad\",\"Path\":\"x.exe\",\"WindowPlacement\":\"SpecificMonitor\"}")]
    [InlineData("{\"Shortcut\":\"bad\",\"Path\":\"x.exe\",\"RunAsAdministrator\":1}")]
    [InlineData("{\"Shortcut\":\"bad\",\"Path\":\"x.exe\",\"IconMode\":2147483648}")]
    public void MalformedCommandValuesDoNotDiscardSurroundingValidEntries(string entry)
    {
        var result=SettingsMigration.ParseForImport("[{\"Shortcut\":\"a\",\"Path\":\"a.exe\"},"+entry+",{\"Shortcut\":\"b\",\"Path\":\"b.exe\"}]");
        Assert.Equal(1,result.SkippedInvalid);
        Assert.Collection(result.Commands,c=>Assert.Equal("a",c.Shortcut),c=>Assert.Equal("b",c.Shortcut));
    }

    [Theory]
    [InlineData("{\"Commands\":null}")]
    [InlineData("{\"Commands\":42}")]
    [InlineData("{\"Commands\":[],\"commands\":[]}")]
    [InlineData("{\"Commands\":[42]}")]
    [InlineData("{\"Commands\":[{\"Shortcut\":\"t\",\"Path\":\"\\uD800\"}]}")]
    [InlineData("{\"Commands\":[{\"Shortcut\":\"t\",\"Path\":\"x.exe\",\"RunAsAdministrator\":\"yes\"}]}")]
    public void HostSaveVerificationRejectsMalformedPersistedShapes(string json)
    {
        var folder=Directory.CreateTempSubdirectory("reborn-verify-");
        try
        {
            string file=Path.Combine(folder.FullName,"Settings.json");
            File.WriteAllText(file,json);
            Assert.False(SettingsMigration.VerifySaved(file,new[]{new Command{Shortcut="t",Path="x.exe"}}));
        }
        finally {folder.Delete(true);}
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(@"C:\")]
    public void LegacyLookupWithoutUsableParentOnlyProbesStandardLocations(string? directory)
    {
        var paths=new List<string>();
        Assert.Null(SettingsMigration.FindLegacyFile(directory,path=>{paths.Add(path);return false;},@"C:\roaming",@"C:\local"));
        Assert.Equal(new[]{@"C:\roaming\FlowLauncher\Settings\Plugins\Wox.Plugin.Runner\Settings.json",@"C:\local\Wox.Plugin.Runner\commands.json"},paths);
    }

    [Theory]
    [InlineData("invalid-data")]
    [InlineData("io")]
    [InlineData("denied")]
    [InlineData("json")]
    [InlineData("argument")]
    [InlineData("unsupported")]
    [InlineData("security")]
    public void PersistenceVerificationFailsClosedOnExpectedStorageErrors(string failure)
    {
        int calls=0;
        string Read()
        {
            calls++;
            throw failure switch
            {
                "invalid-data"=>new InvalidDataException("fixture"),
                "io"=>new IOException("fixture"),
                "denied"=>new UnauthorizedAccessException("fixture"),
                "json"=>new JsonException("fixture"),
                "argument"=>new ArgumentException("fixture"),
                "unsupported"=>new NotSupportedException("fixture"),
                _=>new System.Security.SecurityException("fixture")
            };
        }
        Assert.False(SettingsMigration.VerifySavedCore(Read,new[]{new Command{Shortcut="t",Path="tool.exe"}}));
        Assert.Equal(1,calls);
    }

    [Theory]
    [InlineData(nameof(Command.Shortcut),"T")]
    [InlineData(nameof(Command.Description),"changed")]
    [InlineData(nameof(Command.Path),"TOOL.EXE")]
    [InlineData(nameof(Command.WorkingDirectory),@"C:\work")]
    [InlineData(nameof(Command.ArgumentsFormat),"{0}")]
    [InlineData(nameof(Command.RunAsAdministrator),true)]
    [InlineData(nameof(Command.HideConsoleWindow),true)]
    [InlineData(nameof(Command.WindowPlacement),PlacementMode.SpecificMonitor)]
    [InlineData(nameof(Command.MonitorDevice),"monitor")]
    [InlineData(nameof(Command.MoveExistingWindow),true)]
    [InlineData(nameof(Command.IconMode),CommandIconMode.Custom)]
    [InlineData(nameof(Command.CustomIconPath),"fixture.png")]
    public void HostPersistenceVerificationRejectsAnyChangedFieldWithoutNormalizingIt(string field,object value)
    {
        var original=new Command{Shortcut="t",Path="tool.exe"};
        var changed=new Command{Shortcut="t",Path="tool.exe"};
        string Json(Command command)=>JsonSerializer.Serialize(new Settings
        {
            Commands=new System.Collections.ObjectModel.ObservableCollection<Command>{command}
        });
        Assert.True(SettingsMigration.VerifySavedCore(()=>Json(original),new[]{original}));
        typeof(Command).GetProperty(field)!.SetValue(changed,value);
        Assert.False(SettingsMigration.VerifySavedCore(()=>Json(changed),new[]{original}));
    }

    [Fact] public void SavedCommandOrderAndMultiplicityArePartOfVerifiedConfiguration()
    {
        var a=new Command{Shortcut="a",Path="a.exe"};
        var b=new Command{Shortcut="b",Path="b.exe"};
        string Json(params Command[] commands)=>JsonSerializer.Serialize(new Settings
        {
            Commands=new System.Collections.ObjectModel.ObservableCollection<Command>(commands)
        });
        Assert.True(SettingsMigration.VerifySavedCore(()=>Json(a,b),new[]{a,b}));
        Assert.False(SettingsMigration.VerifySavedCore(()=>Json(b,a),new[]{a,b}));
        Assert.False(SettingsMigration.VerifySavedCore(()=>Json(a,a),new[]{a,b}));
        Assert.False(SettingsMigration.VerifySavedCore(()=>Json(a),new[]{a,b}));
        Assert.False(SettingsMigration.VerifySavedCore(()=>Json(a,b,b),new[]{a,b}));
        Assert.True(SettingsMigration.VerifySavedCore(()=>Json(),Array.Empty<Command>()));
    }

    [Theory]
    [InlineData("FF")]
    [InlineData("FE")]
    [InlineData("EFBB")]
    [InlineData("FFFE41")]
    [InlineData("FEFF00")]
    [InlineData("FFFE0000410000")]
    [InlineData("0000FEFF000041")]
    public void TruncatedUnicodeSequencesNeverProduceReplacementText(string hex)
        => Assert.Throws<InvalidDataException>(()=>SettingsMigration.DecodeSettings(Convert.FromHexString(hex)));

    // Every persisted string must reject deferred JSON decoding failures.
    // The malformed record is skipped during import, but cannot be ignored
    // when verifying the exact persisted host payload.
    [Theory]
    [InlineData("Shortcut","D800")]
    [InlineData("Shortcut","DBFF")]
    [InlineData("Shortcut","DC00")]
    [InlineData("Shortcut","DFFF")]
    [InlineData("Description","D800")]
    [InlineData("Description","DBFF")]
    [InlineData("Description","DC00")]
    [InlineData("Description","DFFF")]
    [InlineData("Path","D800")]
    [InlineData("Path","DBFF")]
    [InlineData("Path","DC00")]
    [InlineData("Path","DFFF")]
    [InlineData("WorkingDirectory","D800")]
    [InlineData("WorkingDirectory","DBFF")]
    [InlineData("WorkingDirectory","DC00")]
    [InlineData("WorkingDirectory","DFFF")]
    [InlineData("ArgumentsFormat","D800")]
    [InlineData("ArgumentsFormat","DBFF")]
    [InlineData("ArgumentsFormat","DC00")]
    [InlineData("ArgumentsFormat","DFFF")]
    [InlineData("MonitorDevice","D800")]
    [InlineData("MonitorDevice","DBFF")]
    [InlineData("MonitorDevice","DC00")]
    [InlineData("MonitorDevice","DFFF")]
    [InlineData("CustomIconPath","D800")]
    [InlineData("CustomIconPath","DBFF")]
    [InlineData("CustomIconPath","DC00")]
    [InlineData("CustomIconPath","DFFF")]
    public void UnpairedEscapedSurrogateInAnyStringFieldDoesNotPoisonOtherImportsOrConfirmSave(string field,string code)
    {
        var original=new Command{Shortcut="fixture",Path="fixture.exe",Description="text",
            WorkingDirectory=@"C:\fixture",ArgumentsFormat="{0}",MonitorDevice="display",CustomIconPath="icon.png"};
        var properties=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(JsonSerializer.Serialize(original))!;
        var record="{"+string.Join(",",System.Linq.Enumerable.Select(properties,p=>
            JsonSerializer.Serialize(p.Key)+":"+(p.Key==field?"\"before\\u"+code+"after\"":p.Value.GetRawText())))+"}";
        string valid=JsonSerializer.Serialize(original);
        string array="["+valid+","+record+","+valid.Replace("\"fixture\"","\"other\"")+"]";
        var imported=SettingsMigration.ParseForImport(array);
        Assert.Equal(1,imported.SkippedInvalid);
        Assert.Collection(imported.Commands,c=>Assert.Equal("fixture",c.Shortcut),c=>Assert.Equal("other",c.Shortcut));
        Assert.False(SettingsMigration.VerifySavedCore(()=>"{\"Commands\":["+record+"]}",new[]{original}));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void SettingsSavePreflightEnforcesExactSerializedByteLimit(int offset)
    {
        var command=new Command{Shortcut="fixture",Path="fixture.exe"};
        var settings=new Settings{Commands=new System.Collections.ObjectModel.ObservableCollection<Command>{command}};
        var options=new JsonSerializerOptions{WriteIndented=true};
        int overhead=JsonSerializer.SerializeToUtf8Bytes(settings,options).Length;
        command.Description=new string('x',SettingsMigration.MaxSettingsBytes-overhead+offset);
        Assert.Equal(SettingsMigration.MaxSettingsBytes+offset,JsonSerializer.SerializeToUtf8Bytes(settings,options).Length);
        if(offset>0)Assert.Throws<InvalidDataException>(()=>SettingsMigration.ValidateSavePayload(settings));
        else SettingsMigration.ValidateSavePayload(settings);
    }

    [Theory]
    [InlineData(-1,false)]
    [InlineData(0,false)]
    [InlineData(1,false)]
    [InlineData(-1,true)]
    [InlineData(0,true)]
    [InlineData(1,true)]
    public void BoundedFileReaderIncludesBomInExactByteLimit(int offset,bool bom)
    {
        int length=SettingsMigration.MaxSettingsBytes+offset;
        byte[] bytes=new byte[length];
        Array.Fill(bytes,(byte)' ');
        int start=0;
        if(bom){bytes[0]=0xEF;bytes[1]=0xBB;bytes[2]=0xBF;start=3;}
        bytes[start]=(byte)'[';bytes[start+1]=(byte)']';
        using var stream=new MemoryStream(bytes);
        if(offset>0)
        {
            Assert.Throws<InvalidDataException>(()=>SettingsMigration.ReadText(stream));
            Assert.Equal(0L,stream.Position);
        }
        else
        {
            var json=SettingsMigration.ReadText(stream);
            Assert.Equal(length-start,json.Length);
            Assert.Empty(SettingsMigration.Parse(json));
            Assert.Equal((long)length,stream.Position);
        }
    }

    [Theory]
    [InlineData("Shortcut")]
    [InlineData("Description")]
    [InlineData("Path")]
    [InlineData("WorkingDirectory")]
    [InlineData("ArgumentsFormat")]
    [InlineData("RunAsAdministrator")]
    [InlineData("HideConsoleWindow")]
    [InlineData("WindowPlacement")]
    [InlineData("MonitorDevice")]
    [InlineData("MoveExistingWindow")]
    [InlineData("IconMode")]
    [InlineData("CustomIconPath")]
    public void EscapedCaseDuplicateOfEveryPersistedPropertyIsAmbiguous(string field)
    {
        var command=new Command{Shortcut="fixture",Path="fixture.exe"};
        var serialized=JsonSerializer.Serialize(command);
        using var doc=JsonDocument.Parse(serialized);
        string duplicate="\\u"+((int)char.ToLowerInvariant(field[0])).ToString("X4")+field[1..];
        string record=serialized[..^1]+",\""+duplicate+"\":"+doc.RootElement.GetProperty(field).GetRawText()+"}";
        var imported=SettingsMigration.ParseForImport("["+serialized+","+record+"]");
        Assert.Equal(1,imported.SkippedInvalid);
        Assert.True(SettingsMigration.SameCommand(command,Assert.Single(imported.Commands)));
        Assert.False(SettingsMigration.VerifySavedCore(()=>"{\"Commands\":["+record+"]}",new[]{command}));
    }

    [Theory]
    [InlineData("collection")]
    [InlineData("record")]
    public void SavePreflightRejectsMissingCollectionOrRecordWithExplicitDataError(string mode)
    {
        var settings=new Settings();
        if(mode=="collection")settings.Commands=null!;
        else settings.Commands.Add(null!);
        Assert.Throws<InvalidDataException>(()=>SettingsMigration.ValidateSavePayload(settings));
    }

    [Theory]
    [InlineData(nameof(Command.Description))]
    [InlineData(nameof(Command.WorkingDirectory))]
    [InlineData(nameof(Command.ArgumentsFormat))]
    [InlineData(nameof(Command.MonitorDevice))]
    [InlineData(nameof(Command.CustomIconPath))]
    public void OptionalLegacyNullTextCanBeSerializedWithoutUnicodeReplacement(string field)
    {
        var command=new Command{Shortcut="fixture",Path="fixture.exe"};
        typeof(Command).GetProperty(field)!.SetValue(command,null);
        var settings=new Settings();settings.Commands.Add(command);
        SettingsMigration.ValidateSavePayload(settings);
        string json=JsonSerializer.Serialize(settings);
        Assert.True(SettingsMigration.VerifySavedCore(()=>json,new[]{command}));
        Assert.Null(typeof(Command).GetProperty(field)!.GetValue(command));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("relative")]
    [InlineData(@"C:relative")]
    [InlineData(@"\relative")]
    [InlineData("C:\\bad\0profile")]
    [InlineData("https://example.com")]
    public void InvalidMigrationRootsCannotReadRelativeOrTruncatedFiles(string root)
    {
        Assert.Null(SettingsMigration.FindLegacyFile(root,
            _=>throw new InvalidOperationException("No usable profile root"),root,root));
    }

    [Theory]
    [InlineData("argument",0)]
    [InlineData("unsupported",0)]
    [InlineData("io",0)]
    [InlineData("denied",0)]
    [InlineData("security",0)]
    [InlineData("argument",1)]
    [InlineData("unsupported",1)]
    [InlineData("io",1)]
    [InlineData("denied",1)]
    [InlineData("security",1)]
    [InlineData("argument",2)]
    [InlineData("unsupported",2)]
    [InlineData("io",2)]
    [InlineData("denied",2)]
    [InlineData("security",2)]
    [InlineData("argument",3)]
    [InlineData("unsupported",3)]
    [InlineData("io",3)]
    [InlineData("denied",3)]
    [InlineData("security",3)]
    public void UnavailableLegacyCandidateDoesNotMaskNextCandidate(string kind,int failAt)
    {
        string[] candidates={
            @"C:\profile\Wox.Plugin.Runner\Settings.json",
            @"C:\profile\Wox.Plugin.Runner\Settings\commands.json",
            @"C:\roaming\FlowLauncher\Settings\Plugins\Wox.Plugin.Runner\Settings.json",
            @"C:\local\Wox.Plugin.Runner\commands.json"
        };
        var probes=new List<string>();
        var found=SettingsMigration.FindLegacyFile(@"C:\profile\Reborn",path=>
        {
            int index=probes.Count;probes.Add(path);
            Assert.Equal(candidates[index],path);
            if(index==failAt)throw kind switch
            {
                "argument"=>new ArgumentException("fixture"),
                "unsupported"=>new NotSupportedException("fixture"),
                "io"=>new IOException("fixture"),
                "denied"=>new UnauthorizedAccessException("fixture"),
                _=>new System.Security.SecurityException("fixture")
            };
            return index==failAt+1;
        },@"C:\roaming",@"C:\local");
        Assert.Equal(failAt==3?null:candidates[failAt+1],found);
        Assert.Equal(Math.Min(failAt+2,4),probes.Count);
    }

    [Theory]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void OnlyAvailableStandardMigrationRootsAreProbed(bool roaming,bool local)
    {
        var probes=new List<string>();
        Assert.Null(SettingsMigration.FindLegacyFile(null,path=>{probes.Add(path);return false;},
            roaming?@"C:\roaming":"",local?@"C:\local":""));
        Assert.Equal((roaming?1:0)+(local?1:0),probes.Count);
        if(roaming)Assert.StartsWith(@"C:\roaming\",probes[0]);
        if(local)Assert.StartsWith(@"C:\local\",probes[^1]);
    }

    [Theory]
    [InlineData("placement",-1)]
    [InlineData("placement",5)]
    [InlineData("placement",int.MaxValue)]
    [InlineData("icon",-1)]
    [InlineData("icon",3)]
    [InlineData("icon",int.MaxValue)]
    public void SavePreflightRejectsUnknownModesButLegacyImportStillNormalizes(string field,int invalid)
    {
        var settings=new Settings();
        var command=new Command{Shortcut="fixture",Path="fixture.exe"};
        settings.Commands.Add(command);
        if(field=="placement")command.WindowPlacement=(PlacementMode)invalid;
        else command.IconMode=(CommandIconMode)invalid;
        Assert.Throws<InvalidDataException>(()=>SettingsMigration.ValidateSavePayload(settings));
        var normalized=Assert.Single(SettingsMigration.Parse(JsonSerializer.Serialize(settings)));
        Assert.Equal(PlacementMode.SystemDefault,normalized.WindowPlacement);
        Assert.Equal(CommandIconMode.Automatic,normalized.IconMode);
        settings.Commands[0]=normalized;
        SettingsMigration.ValidateSavePayload(settings);
    }

    // d737b66 coverage: deferred deserialization failures at 79, 140/142.
    [Theory]
    [InlineData("invalid-operation")]
    [InlineData("json")]
    [InlineData("null")]
    public void ImportDecoderFailureRejectsOnlyAffectedRecord(string mode)
    {
        const string json="""[{"Shortcut":"a","Path":"a.exe"},{"Shortcut":"bad","Path":"bad.exe"},{"Shortcut":"b","Path":"b.exe"}]""";
        var result=SettingsMigration.ParseForImportCore(json,element=>
        {
            if(element.GetProperty("Shortcut").GetString()=="bad")
            {
                if(mode=="invalid-operation")throw new InvalidOperationException("deferred decode");
                if(mode=="json")throw new JsonException("malformed record");
                return null;
            }
            return element.Deserialize<Command>();
        });
        Assert.Equal(1,result.SkippedInvalid);
        Assert.Equal(new[]{"a","b"},System.Linq.Enumerable.Select(result.Commands,c=>c.Shortcut));
    }

    [Theory]
    [InlineData("invalid-operation")]
    [InlineData("json")]
    [InlineData("null")]
    [InlineData("null-collection")]
    [InlineData("valid")]
    public void SaveDecoderMustProduceExactValidHostObject(string mode)
    {
        var command=new Command{Shortcut="fixture",Path="fixture.exe"};
        var settings=new Settings();settings.Commands.Add(command);
        string json=JsonSerializer.Serialize(settings);
        int reads=0;
        bool verified=SettingsMigration.VerifySavedCore(()=>json,new[]{command},element=>
        {
            reads++;
            Assert.Equal(JsonValueKind.Array,element.GetProperty("Commands").ValueKind);
            return mode switch
            {
                "invalid-operation"=>throw new InvalidOperationException("deferred decode"),
                "json"=>throw new JsonException("bad host object"),
                "null"=>null,
                "null-collection"=>new Settings{Commands=null!},
                _=>element.Deserialize<Settings>()
            };
        });
        Assert.Equal(mode=="valid",verified);
        Assert.Equal(1,reads);
    }

    [Theory]
    [InlineData("argument")]
    [InlineData("unsupported")]
    [InlineData("io")]
    [InlineData("denied")]
    [InlineData("security")]
    public void FailedLegacyParentLookupDoesNotPreventStandardProfileSearch(string kind)
    {
        const string expected=@"C:\roaming\FlowLauncher\Settings\Plugins\Wox.Plugin.Runner\Settings.json";
        var probes=new List<string>();
        Assert.Equal(expected,SettingsMigration.FindLegacyFile(@"C:\profile\Reborn",
            path=>{probes.Add(path);return path==expected;},@"C:\roaming",@"C:\local",
            _=>throw (kind switch
            {
                "argument"=>new ArgumentException("fixture"),
                "unsupported"=>new NotSupportedException("fixture"),
                "io"=>new IOException("fixture"),
                "denied"=>new UnauthorizedAccessException("fixture"),
                _=>(Exception)new System.Security.SecurityException("fixture")
            })));
        Assert.Equal(expected,Assert.Single(probes));
    }

    // Exercise the original parent lookup gap with malformed successful
    // results as well as exceptions. Never probe a relative migration path.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"relative\settings")]
    [InlineData("C:\\bad\0root")]
    public void MalformedLegacyParentResultFallsThroughToAbsoluteProfile(string? parent)
    {
        const string expected=@"C:\local\Wox.Plugin.Runner\commands.json";
        var probes=new List<string>();
        int parentReads=0;
        var found=SettingsMigration.FindLegacyFile(@"C:\profile\Reborn",path=>
        {
            probes.Add(path);
            Assert.Equal(expected,path);
            return true;
        },"",@"C:\local",path=>
        {
            parentReads++;
            Assert.Equal(@"C:\profile\Reborn",path);
            return parent;
        });
        Assert.Equal(expected,found);
        Assert.Equal(expected,Assert.Single(probes));
        Assert.Equal(1,parentReads);
    }
}
