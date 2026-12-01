using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Xunit;
using static Flow.Launcher.Plugin.Runner.Reborn.Infrastructure.ExecutablePathResolver;

namespace RunnerReborn.Tests;

public class ResolverOperationsTests
{
    private static string? Resolve(string? path,ResolutionOperations ops,string? directory=null,bool remote=false,bool literal=false)
        => ResolveWith(path,directory,remote,literal,ops);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("bad\0path")]
    [InlineData(@"C:tool.exe")]
    [InlineData(@"\tool.exe")]
    public void InvalidOrDriveRelativeInputDoesNotTouchFilesystem(string? path)
    {
        var ops=new ResolutionOperations
        {
            Exists=_=>throw new InvalidOperationException("No file probe"),
            IsRemote=_=>throw new InvalidOperationException("No drive probe"),
            Directories=()=>throw new InvalidOperationException("No search"),
            RegisteredApp=(_,_)=>throw new InvalidOperationException("No registry")
        };
        Assert.Null(Resolve(path,ops));
    }

    [Theory]
    [InlineData("https://example.com/a%20b")]
    [InlineData("mailto:example@example.com")]
    [InlineData("shell:Downloads")]
    public void ProtocolsAreReturnedWithoutFileOrRegistryAccess(string path)
    {
        var ops=new ResolutionOperations
        {
            Exists=_=>throw new InvalidOperationException("No file probe"),
            Directories=()=>throw new InvalidOperationException("No search"),
            RegisteredApp=(_,_)=>throw new InvalidOperationException("No registry")
        };
        Assert.Equal(path,Resolve(path,ops));
    }

    [Theory]
    [InlineData(@"C:\fixture\app.exe")]
    [InlineData("file:///C:/fixture/app.exe")]
    public void AbsoluteAndFileUriPathsUseSameFileIdentity(string path)
    {
        const string expected=@"C:\fixture\app.exe";
        var probes=new List<string>();
        var ops=new ResolutionOperations
        {
            IsRemote=_=>false,
            Exists=p=>{probes.Add(p);return true;},
            FullPath=p=>p,
            Directories=()=>throw new InvalidOperationException("No search")
        };
        Assert.Equal(expected,Resolve(path,ops));
        Assert.Equal(expected,Assert.Single(probes));
    }

    [Theory]
    [InlineData(@"\\server\share\short~1")]
    [InlineData(@"\\?\UNC\server\share\short~1")]
    [InlineData(@"Z:\short~1")]
    public void LocalOnlyRelativeResolutionRejectsNetworkBaseBeforeNormalization(string directory)
    {
        var ops=new ResolutionOperations
        {
            IsRemote=p=>{Assert.Equal(directory,p);return true;},
            FullPathRelative=(_,_)=>throw new InvalidOperationException("Must not expand remote short names"),
            Exists=_=>throw new InvalidOperationException("Must not probe remote share")
        };
        Assert.Null(Resolve(@".\tool.exe",ops,directory));
    }

    [Fact] public void AllowedNetworkResolutionCanonicalizesAndProbesExplicitRelativePath()
    {
        const string directory=@"\\server\share\folder",file=@"\\server\share\folder\tool.exe";
        var ops=new ResolutionOperations
        {
            IsRemote=_=>throw new InvalidOperationException("Remote policy not requested"),
            FullPathRelative=(p,d)=>{Assert.Equal(@".\tool.exe",p);Assert.Equal(directory,d);return file;},
            Exists=p=>p==file,
            FullPath=p=>p
        };
        Assert.Equal(file,Resolve(@".\tool.exe",ops,directory,remote:true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative")]
    [InlineData(@"C:relative")]
    public void RelativeExecutableWithoutAbsoluteBaseDoesNotSearchPath(string? directory)
    {
        var ops=new ResolutionOperations
        {
            FullPathRelative=(_,_)=>throw new InvalidOperationException("No absolute directory"),
            Directories=()=>throw new InvalidOperationException("Explicit relative path must not use PATH"),
            Exists=_=>throw new InvalidOperationException("No file probe")
        };
        Assert.Null(Resolve(@".\tool.exe",ops,directory));
    }

    [Fact] public void LiteralExplorerBaseDoesNotExpandEnvironmentPlaceholders()
    {
        const string directory=@"C:\%REBORN_LITERAL_TEST%\folder";
        const string expected=directory+@"\tool.exe";
        var ops=new ResolutionOperations
        {
            IsRemote=_=>false,
            FullPathRelative=(p,d)=>{Assert.Equal(directory,d);return expected;},
            Exists=p=>p==expected,
            FullPath=p=>p
        };
        Assert.Equal(expected,Resolve(@".\tool.exe",ops,directory,literal:true));
    }

    [Theory]
    [InlineData("argument")]
    [InlineData("unsupported")]
    [InlineData("io")]
    [InlineData("denied")]
    [InlineData("security")]
    public void FailureInOneSearchDirectoryDoesNotMaskLaterExecutable(string failure)
    {
        var probes=new List<string>();
        var ops=new ResolutionOperations
        {
            IsRemote=_=>false,
            Directories=()=>new[]{@"C:\broken",@"C:\good"},
            Exists=p=>
            {
                probes.Add(p);
                if(p.StartsWith(@"C:\broken",StringComparison.Ordinal))
                    throw Failure(failure);
                return p==@"C:\good\tool.exe";
            },
            FullPath=p=>p,
            RegisteredApp=(_,_)=>throw new InvalidOperationException("PATH hit must win")
        };
        Assert.Equal(@"C:\good\tool.exe",Resolve("tool.exe",ops));
        Assert.Equal(new[]{@"C:\broken\tool.exe",@"C:\good\tool.exe"},probes);
    }

    private static Exception Failure(string failure)=>failure switch
    {
        "argument"=>new ArgumentException("fixture"),
        "unsupported"=>new NotSupportedException("fixture"),
        "io"=>new IOException("fixture"),
        "denied"=>new UnauthorizedAccessException("fixture"),
        "security"=>new SecurityException("fixture"),
        _=>throw new ArgumentOutOfRangeException(nameof(failure))
    };

    [Theory]
    [InlineData("argument")]
    [InlineData("unsupported")]
    [InlineData("io")]
    [InlineData("denied")]
    [InlineData("security")]
    public void AbsoluteProbeFailuresReturnUnresolved(string failure)
    {
        var ops=new ResolutionOperations{IsRemote=_=>false,Exists=_=>throw Failure(failure)};
        Assert.Null(Resolve(@"C:\fixture\tool.exe",ops));
    }

    [Fact] public void PathExtensionOrderAndExactNamePrecedenceArePreserved()
    {
        var probes=new List<string>();
        var ops=new ResolutionOperations
        {
            IsRemote=_=>false,
            Directories=()=>new[]{@"C:\fixture"},
            PathExtensions=()=>".CMD;.EXE;.cmd",
            Exists=p=>{probes.Add(p);return p.EndsWith(".EXE",StringComparison.Ordinal);},
            FullPath=p=>p,
            RegisteredApp=(_,_)=>throw new InvalidOperationException("PATH hit must win")
        };
        Assert.Equal(@"C:\fixture\tool.EXE",Resolve("tool",ops));
        Assert.Equal(new[]{@"C:\fixture\tool",@"C:\fixture\tool.CMD",@"C:\fixture\tool.EXE"},probes);
        probes.Clear();
        Assert.Null(Resolve("tool.bat",new ResolutionOperations
        {
            IsRemote=_=>false,Directories=()=>new[]{@"C:\fixture"},
            Exists=p=>{probes.Add(p);return false;},RegisteredApp=(_,_)=>null,
            PathExtensions=()=>throw new InvalidOperationException("Explicit extension must not use PATHEXT")
        }));
        Assert.Equal(@"C:\fixture\tool.bat",Assert.Single(probes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RegisteredAppIsOnlyConsultedAfterSearchAndReceivesRemotePolicy(bool remote)
    {
        var calls=new List<string>();
        var ops=new ResolutionOperations
        {
            IsRemote=p=>p.StartsWith(@"\\",StringComparison.Ordinal),
            Directories=()=>new[]{@"\\server\share",@"C:\missing"},
            Exists=p=>{calls.Add(p);return false;},
            RegisteredApp=(name,allowed)=>{Assert.Equal("tool.exe",name);Assert.Equal(remote,allowed);calls.Add("registry");return @"C:\registered\tool.exe";}
        };
        Assert.Equal(@"C:\registered\tool.exe",Resolve("tool.exe",ops,remote:remote));
        Assert.Equal(remote?new[]{@"\\server\share\tool.exe",@"C:\missing\tool.exe","registry"}:new[]{@"C:\missing\tool.exe","registry"},calls);
    }

    [Fact] public void RemoteAbsolutePathIsNotProbedWhenLocalOnly()
    {
        var ops=new ResolutionOperations{IsRemote=_=>true,Exists=_=>throw new InvalidOperationException("No remote probe")};
        Assert.Null(Resolve(@"\\server\share\tool.exe",ops));
    }
}
