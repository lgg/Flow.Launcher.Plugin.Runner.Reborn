using System;
using System.IO;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Flow.Launcher.Plugin.Runner.Reborn;

namespace RunnerReborn.Tests;

public class PathResolutionTests
{
    [Fact] public void BlankAndMissingPaths()
    {
        Assert.Null(ExecutablePathResolver.Resolve(null));
        Assert.Null(ExecutablePathResolver.Resolve(" "));
        Assert.Null(ExecutablePathResolver.Resolve("runner-reborn-missing-" + Guid.NewGuid()));
    }

    [Fact] public void QuotedDirectory() => Assert.Equal(@"C:\", ExecutablePathResolver.Normalize("\"C:\\\""));

    [Fact] public void ProtocolsAndWorkingDirectory()
    {
        Assert.Equal("https://example.com/a", ExecutablePathResolver.Resolve("https://example.com/a"));
        Assert.Null(ExecutablePathResolver.WorkingDirectory("", "https://example.com/a", () => null));
        Assert.Equal(@"C:\Explorer", ExecutablePathResolver.WorkingDirectory("{explorer}", @"C:\app\test.exe", () => @"C:\Explorer"));
        Assert.Equal(@"C:\app", ExecutablePathResolver.WorkingDirectory("", @"C:\app\test.exe", () => null));
        Assert.Equal(@"C:\app", ExecutablePathResolver.WorkingDirectory("{explorer}", @"C:\app\test.exe", () => null));
    }

    [Fact] public void PathAndPathext()
    {
        var folder = Directory.CreateTempSubdirectory("reborn tests ");
        var originalPath = Environment.GetEnvironmentVariable("PATH");
        var originalExt = Environment.GetEnvironmentVariable("PATHEXT");
        var originalVariable = Environment.GetEnvironmentVariable("REBORN_TEST_PATH");
        try
        {
            string name = "runner-reborn-fixture-" + Guid.NewGuid().ToString("N");
            string path = Path.Combine(folder.FullName, name + ".cmd");
            File.WriteAllText(path, "@echo off");
            Environment.SetEnvironmentVariable("PATH", folder.FullName);
            Environment.SetEnvironmentVariable("PATHEXT", ".CMD");
            Environment.SetEnvironmentVariable("REBORN_TEST_PATH", folder.FullName);
            Assert.Equal(path, ExecutablePathResolver.Resolve(name), ignoreCase: true);
            Assert.Equal(path, ExecutablePathResolver.Resolve("\"%REBORN_TEST_PATH%\\" + name + ".cmd\""), ignoreCase: true);
            Assert.Equal(folder.FullName, ExecutablePathResolver.WorkingDirectory("\"%REBORN_TEST_PATH%\"", path, () => null));
            Assert.False(ExecutablePathResolver.CanResolve(".\\" + name));
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", originalPath);
            Environment.SetEnvironmentVariable("PATHEXT", originalExt);
            Environment.SetEnvironmentVariable("REBORN_TEST_PATH", originalVariable);
            folder.Delete(true);
        }
    }

    [Fact] public void RealSystemExecutable()
        => Assert.Equal(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ExecutablePathResolver.Resolve("cmd.exe"), ignoreCase: true);

#if !HELPER_TESTS
    [Fact] public void MissingCustomIconFallsBack()
        => Assert.Equal(CommandIconService.DefaultIcon,
            CommandIconService.Resolve(new Command { IconMode = CommandIconMode.Custom, CustomIconPath = "nonexistent.png" }));
#endif
    [Fact] public void RelativePathRequiresExplicitAbsoluteDirectory()
    {
        var folder=Directory.CreateTempSubdirectory("reborn relative ");
        try
        {
            var script=System.IO.Path.Combine(folder.FullName,"task.cmd");
            System.IO.File.WriteAllText(script,"@echo off");
            Assert.Equal(script,ExecutablePathResolver.Resolve(@".\task.cmd",folder.FullName),ignoreCase:true);
            Assert.Null(ExecutablePathResolver.Resolve(@".\task.cmd"));
            Assert.Equal(Path.TrimEndingDirectorySeparator(folder.FullName),Path.TrimEndingDirectorySeparator(ExecutablePathResolver.WorkingDirectory(".",script,()=>null)!),ignoreCase:true);
        }
        finally { folder.Delete(true); }
    }

    [Fact] public void PathextNormalizesAndRejectsDirectorySegments()
    {
        Assert.Equal(new[]{".EXE",".cmd"},ExecutablePathResolver.Extensions(" EXE ; .cmd; .CMD; ..\\bad"));
        Assert.Contains(".exe",ExecutablePathResolver.Extensions("  ; "));
    }
    [Fact] public void UrlTextIsNotExpandedAsEnvironmentVariables()
    {
        const string key="REBORN_URL_TEST";
        var old=Environment.GetEnvironmentVariable(key);
        try
        {
            Environment.SetEnvironmentVariable(key,"different");
            const string url="https://example.com/%REBORN_URL_TEST%20";
            Assert.Equal(url,ExecutablePathResolver.Resolve(url));
            Assert.Equal(url,ExecutablePathResolver.Normalize("\""+url+"\""));
        }
        finally { Environment.SetEnvironmentVariable(key,old); }
    }

    [Fact] public void DriveRelativePathIsNotUri()
    {
        Assert.False(ExecutablePathResolver.IsUrl("C:relative.exe"));
        Assert.Null(ExecutablePathResolver.Resolve("C:relative.exe"));
    }
    [Fact] public void WorkingDirectoryCannotShadowSystemExecutable()
    {
        var folder=Directory.CreateTempSubdirectory("reborn shadow ");
        try
        {
            string fake=Path.Combine(folder.FullName,"cmd.exe");
            File.WriteAllText(fake,"not a real executable");
            Assert.Equal(Path.Combine(Environment.SystemDirectory,"cmd.exe"),
                ExecutablePathResolver.Resolve("cmd.exe",folder.FullName),ignoreCase:true);
            Assert.Equal(fake,ExecutablePathResolver.Resolve(@".\cmd.exe",folder.FullName),ignoreCase:true);
        }
        finally { folder.Delete(true); }
    }

    [Fact] public void BareNamesDoNotImplicitlySearchWorkingDirectory()
    {
        var folder=Directory.CreateTempSubdirectory("reborn untrusted ");
        try
        {
            string name=Guid.NewGuid().ToString("N")+".cmd";
            string path=Path.Combine(folder.FullName,name);
            File.WriteAllText(path,"@echo off");
            Assert.Null(ExecutablePathResolver.Resolve(name,folder.FullName));
            Assert.Equal(path,ExecutablePathResolver.Resolve(@".\"+name,folder.FullName),ignoreCase:true);
        }
        finally { folder.Delete(true); }
    }
    [Fact] public void ExplorerDirectoryIsNotExpandedAsASecondTemplate()
    {
        const string key="REBORN_LITERAL_FOLDER_TEST";
        var old=Environment.GetEnvironmentVariable(key);
        var folder=Directory.CreateTempSubdirectory("reborn literal ");
        try
        {
            Environment.SetEnvironmentVariable(key,"different");
            var directory=Directory.CreateDirectory(Path.Combine(folder.FullName,"%"+key+"%"));
            var path=Path.Combine(directory.FullName,"tool.cmd");
            File.WriteAllText(path,"@echo off");
            Assert.Equal(directory.FullName,ExecutablePathResolver.WorkingDirectory("{explorer}",path,()=>directory.FullName));
            Assert.Equal(path,ExecutablePathResolver.Resolve(@".\tool.cmd",directory.FullName,workingDirectoryIsLiteral:true),ignoreCase:true);
            Assert.Null(ExecutablePathResolver.Resolve(@".\tool.cmd",directory.FullName));
        }
        finally { Environment.SetEnvironmentVariable(key,old);folder.Delete(true); }
    }

    [Fact] public void FileUriWorkingDirectoryIsConvertedToLocalPath()
    {
        var directory=Directory.CreateTempSubdirectory("reborn file uri ");
        try
        {
            var path=Path.Combine(directory.FullName,"tool.cmd");
            File.WriteAllText(path,"@echo off");
            var uri=new Uri(directory.FullName+Path.DirectorySeparatorChar).AbsoluteUri;
            Assert.Equal(path,ExecutablePathResolver.Resolve(@".\tool.cmd",uri),ignoreCase:true);
            Assert.Equal(Path.TrimEndingDirectorySeparator(directory.FullName),
                Path.TrimEndingDirectorySeparator(ExecutablePathResolver.WorkingDirectory(uri,path,()=>null)!),ignoreCase:true);
        }
        finally { directory.Delete(true); }
    }
    [Fact] public void BrowsedExecutableAndDirectoryStayLiteralWhenEnvironmentChanges()
    {
        const string key="REBORN_PICKER_PATH_TEST";
        var old=Environment.GetEnvironmentVariable(key);
        var folder=Directory.CreateTempSubdirectory("reborn picker ");
        try
        {
            var directory=Directory.CreateDirectory(Path.Combine(folder.FullName,"%"+key+"% #"));
            var path=Path.Combine(directory.FullName,"tool%25.cmd");
            File.WriteAllText(path,"@echo off");
            var configuredPath=ExecutablePathResolver.FormatSelectedPath(path);
            var configuredDirectory=ExecutablePathResolver.FormatSelectedPath(directory.FullName);
            Environment.SetEnvironmentVariable(key,"other");
            Assert.Equal(path,ExecutablePathResolver.Resolve(configuredPath),ignoreCase:true);
            Assert.Equal(directory.FullName,ExecutablePathResolver.WorkingDirectory(configuredDirectory,path,()=>null),ignoreCase:true);
            Assert.Equal(path,ExecutablePathResolver.Resolve(@".\tool%25.cmd",configuredDirectory),ignoreCase:true);
        }
        finally { Environment.SetEnvironmentVariable(key,old);folder.Delete(true); }
    }

    [Fact] public void SelectedUncPathRoundTripsWithoutAccessingShare()
    {
        const string path=@"\\server\share\%TEMP% #\tool.cmd";
        Assert.Equal(path,ExecutablePathResolver.NormalizeDirectory(ExecutablePathResolver.FormatSelectedPath(path)),ignoreCase:true);
    }

    [Fact] public void OrdinarySelectedPathRetainsReadableDosForm()
        => Assert.Equal(@"C:\Program Files\tool.exe",ExecutablePathResolver.FormatSelectedPath(@"C:\Program Files\tool.exe"));
    [Fact] public void ExtendedDosPathRetainsDriveClassification()
    {
        var local=Path.Combine(Environment.SystemDirectory,"cmd.exe");
        Assert.False(ExecutablePathResolver.IsRemotePath(local));
        Assert.False(ExecutablePathResolver.IsRemotePath(@"\\?\"+local));
        Assert.True(ExecutablePathResolver.IsRemotePath(@"\\?\UNC\server\share\tool.cmd"));
        Assert.True(ExecutablePathResolver.IsRemotePath(@"\\server\share\tool.cmd"));
    }

    [Fact] public void ConfiguredTemplateValidationUsesResolvedBatchType()
    {
        var folder=Directory.CreateTempSubdirectory("reborn batch validation ");
        var oldPath=Environment.GetEnvironmentVariable("PATH");
        var oldExt=Environment.GetEnvironmentVariable("PATHEXT");
        try
        {
            string name="runner-reborn-"+Guid.NewGuid().ToString("N");
            File.WriteAllText(Path.Combine(folder.FullName,name+".cmd"),"@echo off");
            Environment.SetEnvironmentVariable("PATH",folder.FullName);
            Environment.SetEnvironmentVariable("PATHEXT",".CMD");
            Assert.Throws<FormatException>(()=>LaunchOptions.ValidateConfiguredTemplate(name,null,"%RUNNER_REBORN_ARG_0%"));
            LaunchOptions.ValidateConfiguredTemplate(name,null,"{0}");
            LaunchOptions.ValidateConfiguredTemplate("missing-"+Guid.NewGuid().ToString("N"),null,"%RUNNER_REBORN_ARG_0%");
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH",oldPath);
            Environment.SetEnvironmentVariable("PATHEXT",oldExt);
            folder.Delete(true);
        }
    }
    [Fact] public void LiteralPathEntryWinsBeforeEnvironmentExpansion()
    {
        const string key="REBORN_PATH_LITERAL_PRIORITY";
        var old=Environment.GetEnvironmentVariable(key);
        var oldPath=Environment.GetEnvironmentVariable("PATH");
        var folder=Directory.CreateTempSubdirectory("reborn literal path entry ");
        try
        {
            var literal=Directory.CreateDirectory(Path.Combine(folder.FullName,"%"+key+"%"));
            var expanded=Directory.CreateDirectory(Path.Combine(folder.FullName,"expanded"));
            string name=Guid.NewGuid().ToString("N")+".exe";
            string expected=Path.Combine(literal.FullName,name);
            File.WriteAllText(expected,"literal");
            File.WriteAllText(Path.Combine(expanded.FullName,name),"expanded");
            Environment.SetEnvironmentVariable(key,"expanded");
            Environment.SetEnvironmentVariable("PATH","\""+literal.FullName+"\"");
            Assert.Equal(expected,ExecutablePathResolver.Resolve(name),ignoreCase:true);
            File.Delete(expected);
            Assert.Equal(Path.Combine(expanded.FullName,name),ExecutablePathResolver.Resolve(name),ignoreCase:true);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH",oldPath);
            Environment.SetEnvironmentVariable(key,old);
            folder.Delete(true);
        }
    }

    [Fact] public void LiteralRegistryPathDoesNotExpandASecondTime()
    {
        const string path=@"C:\Apps\%TEMP%\tool.exe";
        Assert.Equal(path,ExecutablePathResolver.UnquoteLiteralPath("\""+path+"\""));
    }
    [Theory]
    [InlineData(@"\\server\share",true)]
    [InlineData(@"\\?\UNC\server\share",true)]
    [InlineData(@"//server/share",true)]
    [InlineData(@"/\server\share",true)]
    [InlineData(@"\\?\C:\local",false)]
    [InlineData(@"Z:\mapped",false)]
    public void UncPathClassificationDoesNotRejectMappedDrive(string path,bool expected)
        => Assert.Equal(expected,ExecutablePathResolver.IsUncPath(path));
    [Theory]
    [InlineData(@"\\?\C:\%TEMP%\folder.\tool.exe")]
    [InlineData(@"\\?\C:\%TEMP%\folder \tool.exe")]
    [InlineData(@"\\?\UNC\server\share\%TEMP%\NUL.exe")]
    public void SelectedExtendedPathCannotSilentlyChangeItsIdentity(string path)
        => Assert.Throws<ArgumentException>(()=>ExecutablePathResolver.FormatSelectedPath(path));

    [Theory]
    [InlineData(@"\\?\C:\%TEMP%\tool.exe",@"C:\%TEMP%\tool.exe")]
    [InlineData(@"\\?\UNC\server\share\%TEMP%\tool.exe",@"\\server\share\%TEMP%\tool.exe")]
    public void OrdinaryExtendedSelectionWithPercentCanRoundTrip(string path,string expected)
        => Assert.Equal(expected,ExecutablePathResolver.NormalizeDirectory(ExecutablePathResolver.FormatSelectedPath(path)),ignoreCase:true);

    [Fact] public void SelectedTrailingWhitespaceIsNotTrimmed()
    {
        const string path="C:\\folder\\name\u00a0";
        Assert.Equal(path,ExecutablePathResolver.Normalize(ExecutablePathResolver.FormatSelectedPath(path)));
    }
    [Fact] public void OverlongRelativeWorkingDirectoryFallsBackWithoutAbortingLaunch()
    {
        const string executable=@"C:\app\tool.exe";
        string requested=new string('x',65536);
        var directory=ExecutablePathResolver.WorkingDirectory(requested,executable,()=>null);
        Assert.Equal(requested,directory);
        Assert.Equal(@"C:\app",LaunchOptions.SelectWorkingDirectory(executable,directory,
            value=>value==@"C:\app",out bool unavailable));
        Assert.True(unavailable);
    }

    [Theory]
    [InlineData("https://example.com/folder")]
    [InlineData("shell:Downloads")]
    public void NonFileUriWorkingDirectoryIsReportedWithoutInventingLocalPath(string requested)
    {
        const string executable=@"C:\app\tool.exe";
        var directory=ExecutablePathResolver.WorkingDirectory(requested,executable,()=>null);
        Assert.Equal(requested,directory);
        Assert.Equal(@"C:\app",LaunchOptions.SelectWorkingDirectory(executable,directory,
            value=>value==@"C:\app",out bool unavailable));
        Assert.True(unavailable);
    }

    [Theory]
    [InlineData("CON",false)]
    [InlineData("PRN",false)]
    [InlineData("AUX",false)]
    [InlineData("NUL",false)]
    [InlineData("CONIN$",false)]
    [InlineData("CONOUT$",false)]
    [InlineData("COM1",false)]
    [InlineData("COM9",false)]
    [InlineData("LPT1",false)]
    [InlineData("LPT9",false)]
    [InlineData("COM¹",false)]
    [InlineData("COM²",false)]
    [InlineData("COM³",false)]
    [InlineData("LPT¹",false)]
    [InlineData("LPT²",false)]
    [InlineData("LPT³",false)]
    [InlineData("con .txt",false)]
    [InlineData("NUL.tar.gz",false)]
    [InlineData("COM3 .exe",false)]
    [InlineData("LPT5 .cmd",false)]
    [InlineData("COM0",true)]
    [InlineData("COM10",true)]
    [InlineData("LPT0",true)]
    [InlineData("LPT10",true)]
    [InlineData("COM4x",true)]
    [InlineData("LPTA",true)]
    [InlineData("CONSOLE",true)]
    [InlineData("AUXILIARY",true)]
    [InlineData("NULfile",true)]
    [InlineData("CONIN",true)]
    [InlineData("CONOUT",true)]
    [InlineData("normal.exe",true)]
    [InlineData("tool%literal%.exe",true)]
    [InlineData("工具.exe",true)]
    public void ExtendedDosIdentityCollapsesOnlyOrdinaryFileNames(string name,bool collapse)
    {
        string normal=@"C:\fixture\"+name;
        string extended=@"\\?\"+normal;
        Assert.Equal(collapse?normal:extended,ExecutablePathResolver.ExecutableIdentity(extended));
        string network=@"\\server\share\"+name;
        string extendedNetwork=@"\\?\UNC\"+network[2..];
        Assert.Equal(collapse?network:extendedNetwork,ExecutablePathResolver.ExecutableIdentity(extendedNetwork));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("relative.exe")]
    [InlineData(@".\relative.exe")]
    [InlineData(@"C:relative.exe")]
    [InlineData(@"\relative.exe")]
    [InlineData("C:\\fixture\\bad\0tool.exe")]
    [InlineData("https://example.com/tool.exe")]
    public void InvalidPickerResultCannotBeStoredAsLiteralFileReference(string path)
        => Assert.Throws<ArgumentException>(()=>ExecutablePathResolver.FormatSelectedPath(path));

    [Theory]
    [InlineData(@"C:\fixture\tool.exe")]
    [InlineData(@"C:\fixture\tool #.exe")]
    [InlineData(@"C:\fixture\tool%TEMP%.exe")]
    [InlineData(@"\\server\share\tool%TEMP%.exe")]
    [InlineData(@"C:\fixture\工具%20😀.exe")]
    [InlineData(@"C:\fixture\literal%2500.exe")]
    [InlineData(@"C:\fixture\folder ")]
    public void LiteralPickerReferenceRoundTripsWithoutResolvingOrAccessingTheFile(string path)
        => Assert.Equal(path,ExecutablePathResolver.NormalizeDirectory(ExecutablePathResolver.FormatSelectedPath(path)),ignoreCase:true);

    [Theory]
    [InlineData(@"\\?\C:\folder%literal%\")]
    [InlineData(@"\\?\UNC\server\share\folder%literal%\")]
    public void ExtendedDirectoryWithPercentAndTrailingSeparatorKeepsDirectoryIdentity(string extended)
    {
        var ordinary=extended.StartsWith(@"\\?\UNC\",StringComparison.Ordinal)
            ? @"\\"+extended[8..] : extended[4..];
        Assert.Equal(ordinary,ExecutablePathResolver.NormalizeDirectory(ExecutablePathResolver.FormatSelectedPath(extended)),ignoreCase:true);
    }

    [Fact]
    public void DeviceNamespaceWithPercentCannotBeStoredAsAnOrdinaryFileUri()
        => Assert.Throws<ArgumentException>(()=>ExecutablePathResolver.FormatSelectedPath(@"\\.\C:\fixture%literal%"));

    [Fact]
    public void AbsentPathextUsesDocumentedDefaults()
        => Assert.Equal(new[]{".exe",".com",".bat",".cmd"},ExecutablePathResolver.Extensions(null));
}
