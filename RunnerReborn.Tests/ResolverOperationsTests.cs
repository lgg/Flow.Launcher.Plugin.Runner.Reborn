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
    [InlineData("bad\0")]
    [InlineData("\0bad")]
    [InlineData("\"bad\0path\"")]
    [InlineData("https://example.com/a\0b")]
    [InlineData("file:///C:/bad\0path.exe")]
    [InlineData("C:\\bad\0path.exe")]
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

    [Theory]
    [InlineData("",false)]
    [InlineData("",true)]
    [InlineData(" ",false)]
    [InlineData(" ",true)]
    [InlineData("relative",false)]
    [InlineData("relative",true)]
    [InlineData(".\\relative",false)]
    [InlineData(".\\relative",true)]
    [InlineData("C:relative",false)]
    [InlineData("C:relative",true)]
    [InlineData("\\rooted",false)]
    [InlineData("\\rooted",true)]
    [InlineData("https://example.com",false)]
    [InlineData("https://example.com",true)]
    [InlineData("C:\\bad\0dir",false)]
    [InlineData("C:\\bad\0dir",true)]
    public void MalformedSearchDirectoryCannotProbeRelativeOrTruncatedPaths(string directory,bool remote)
    {
        const string expected=@"C:\fixture\tool.exe";
        var probes=new List<string>();
        var ops=new ResolutionOperations
        {
            Directories=()=>new[]{directory,@"C:\fixture"},
            IsRemote=p=>{Assert.Equal(expected,p);return false;},
            Exists=p=>{probes.Add(p);return true;},FullPath=p=>p,
            RegisteredApp=(_,_)=>throw new InvalidOperationException("Local hit must win")
        };
        Assert.Equal(expected,Resolve("tool.exe",ops,remote:remote));
        Assert.Equal(expected,Assert.Single(probes));
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void InvalidCanonicalRelativeResultNeverReachesDriveOrFileProbe(bool rooted,bool remote)
    {
        var ops=new ResolutionOperations
        {
            FullPathRelative=(_,_)=>rooted?"C:\\bad\0file.exe":@"relative\file.exe",
            IsRemote=p=>{Assert.Equal(@"C:\fixture",p);return false;},
            Exists=_=>throw new InvalidOperationException("Invalid path must never be probed"),
            Directories=()=>throw new InvalidOperationException("Explicit relative target")
        };
        Assert.Null(Resolve(@".\tool.exe",ops,@"C:\fixture",remote));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("; ;relative;C:relative;\\rooted;https://example.com")]
    [InlineData("C:\\SYSTEM;C:\\windows;C:\\aliases")]
    public void DirectoryEnumerationKeepsFixedPriorityAndFiltersInvalidOrDuplicateEntries(string? path)
    {
        Assert.Equal(new[]{@"C:\system",@"C:\Windows",@"C:\aliases"},
            SearchDirectoriesCore(@"C:\system",@"C:\Windows",path,@"C:\aliases"));
    }

    [Fact]
    public void DirectoryEnumerationPreservesLiteralThenExpandedEntriesAndCaseInsensitiveDeduplication()
    {
        const string variable="REBORN_SEARCH_DIRECTORY_FIXTURE";
        string? prior=Environment.GetEnvironmentVariable(variable);
        try
        {
            Environment.SetEnvironmentVariable(variable,"expanded");
            string literal=@"C:\%"+variable+"%";
            var entries=SearchDirectoriesCore(@"C:\system",@"C:\Windows",
                "\"C:\\one two\";C:\\ONE TWO;"+literal+@";C:\expanded;relative",
                @"C:\aliases").ToArray();
            Assert.Equal(new[]{@"C:\system",@"C:\Windows",@"C:\one two",literal,
                @"C:\expanded",@"C:\aliases"},entries);
        }
        finally {Environment.SetEnvironmentVariable(variable,prior);}
    }

    [Theory]
    [InlineData(0u,false)]
    [InlineData(0u,true)]
    [InlineData(1u,false)]
    [InlineData(1u,true)]
    [InlineData(2u,false)]
    [InlineData(2u,true)]
    [InlineData(3u,false)]
    [InlineData(3u,true)]
    [InlineData(4u,false)]
    [InlineData(4u,true)]
    [InlineData(5u,false)]
    [InlineData(5u,true)]
    [InlineData(6u,false)]
    [InlineData(6u,true)]
    [InlineData(7u,false)]
    [InlineData(7u,true)]
    public void NativeDriveClassificationUsesCanonicalDriveRootAndOnlyRemoteDriveType(uint type,bool extended)
    {
        const string ordinary=@"Z:\fixture\app.exe";
        string path=extended?@"\\?\"+ordinary:ordinary;
        var roots=new List<string>();
        Assert.Equal(type==4,IsRemotePathCore(path,root=>{roots.Add(root);return type;}));
        Assert.Equal(@"Z:\",Assert.Single(roots));
    }

    [Theory]
    [InlineData("\\\\server\\share\\app.exe")]
    [InlineData("//server/share/app.exe")]
    [InlineData("\\\\?\\UNC\\server\\share\\app.exe")]
    [InlineData("\\\\?\\Volume{fixture}\\app.exe")]
    [InlineData("\\\\.\\PhysicalDrive0")]
    [InlineData("\\\\.\\pipe\\fixture")]
    public void NetworkAndDeviceNamespacesDoNotRequireDriveTypeQuery(string path)
        => Assert.True(IsRemotePathCore(path,_=>throw new InvalidOperationException("No drive-type probe")));

    [Theory]
    [InlineData("")]
    [InlineData("relative")]
    public void RootlessPathDoesNotProbeDriveType(string path)
        => Assert.False(IsRemotePathCore(path,_=>throw new InvalidOperationException("No root")));

    [Theory]
    [InlineData("argument")]
    [InlineData("unsupported")]
    [InlineData("io")]
    [InlineData("denied")]
    [InlineData("security")]
    public void WorkingDirectoryCanonicalizationFailuresPreserveRequestedValueForFallback(string kind)
    {
        const string target=@"C:\fixture\app.exe",relative=@"child\folder";
        int calls=0;
        var result=WorkingDirectoryCore(relative,target,()=>throw new InvalidOperationException("No Explorer request"),(path,root)=>
        {
            calls++;
            Assert.Equal(relative,path);
            Assert.Equal(@"C:\fixture",root);
            throw Failure(kind);
        });
        Assert.Equal(relative,result);
        Assert.Equal(1,calls);
        bool unavailable;
        Assert.Equal(@"C:\fixture",LaunchOptions.SelectWorkingDirectory(target,result,
            p=>p==@"C:\fixture",out unavailable));
        Assert.True(unavailable);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("relative")]
    [InlineData("C:relative")]
    [InlineData("\\rooted")]
    [InlineData("C:\\bad\0dir")]
    public void InvalidCanonicalWorkingDirectoryCannotBecomeLaunchDirectory(string canonical)
    {
        const string target=@"C:\fixture\app.exe",relative=@"child\folder";
        var result=WorkingDirectoryCore(relative,target,()=>null,(_,_)=>canonical);
        Assert.Equal(relative,result);
        Assert.Equal(@"C:\fixture",LaunchOptions.SelectWorkingDirectory(target,result,
            p=>p==@"C:\fixture",out bool unavailable));
        Assert.True(unavailable);
    }

    [Theory]
    [InlineData(null,@"C:\fixture")]
    [InlineData("",@"C:\fixture")]
    [InlineData(" ",@"C:\fixture")]
    [InlineData(@"D:\work",@"D:\work")]
    [InlineData(@"D:work",@"D:work")]
    [InlineData(@"\work",@"\work")]
    [InlineData("https://example.com","https://example.com")]
    [InlineData("file:///D:/work",@"D:\work")]
    public void WorkingDirectoryOnlyCanonicalizesExplicitRelativeFilesystemPaths(string? configured,string expected)
        => Assert.Equal(expected,WorkingDirectoryCore(configured,@"C:\fixture\app.exe",
            ()=>throw new InvalidOperationException("No Explorer request"),
            (_,_)=>throw new InvalidOperationException("No relative directory")));

    [Theory]
    [InlineData(null,@"C:\fixture",false)]
    [InlineData("",@"C:\fixture",false)]
    [InlineData(@"D:\work",@"D:\work",false)]
    [InlineData(@"relative",@"C:\fixture\relative",true)]
    public void ExplorerDirectoryIsCapturedOnceAndOnlyRelativeValuesAreCanonicalized(string? explorer,string expected,bool canonicalize)
    {
        int explorerReads=0,canonicalCalls=0;
        var result=WorkingDirectoryCore("{ExPlOrEr}",@"C:\fixture\app.exe",()=>{explorerReads++;return explorer;},(path,root)=>
        {
            canonicalCalls++;
            Assert.Equal(explorer,path);
            Assert.Equal(@"C:\fixture",root);
            return root+@"\"+path;
        });
        Assert.Equal(expected,result);
        Assert.Equal(1,explorerReads);
        Assert.Equal(canonicalize?1:0,canonicalCalls);
    }

    [Theory]
    [InlineData("bad\0path")]
    [InlineData("https://example.com/a\0b")]
    [InlineData("file:///C:/bad\0path")]
    [InlineData("C:\\bad\0path")]
    public void NormalizationPreservesInvalidNulUntilValidation(string path)
    {
        Assert.Equal(path,Normalize(path));
        Assert.False(IsUrl(path));
        Assert.Contains('\0',NormalizeDirectory(path));
    }

    [Fact]
    public void CapturedAbsoluteExecutableKeepsLiteralPercentNames()
    {
        var folder=Directory.CreateTempSubdirectory("reborn-captured-");
        const string key="REBORN_CAPTURED_RESOLVER_FIXTURE";
        var old=Environment.GetEnvironmentVariable(key);
        try
        {
            Environment.SetEnvironmentVariable(key,"different");
            var literal=Path.Combine(folder.FullName,"%"+key+"%.exe");
            var expanded=Path.Combine(folder.FullName,"different.exe");
            File.WriteAllText(literal,"literal");
            File.WriteAllText(expanded,"expanded");
            Assert.Equal(expanded,ExecutablePathResolver.Resolve(literal),ignoreCase:true);
            Assert.Equal(literal,ResolveCaptured(literal,folder.FullName),ignoreCase:true);
        }
        finally { Environment.SetEnvironmentVariable(key,old); folder.Delete(true); }
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative.exe")]
    [InlineData(@"C:relative.exe")]
    [InlineData(@"\relative.exe")]
    [InlineData("C:\\bad\0path.exe")]
    [InlineData(@"\\server\share\tool.exe")]
    public void InvalidOrNewlyRemoteCanonicalExecutableDoesNotMaskLaterSearchResult(string invalid)
    {
        const string first=@"C:\first\tool.exe",good=@"C:\good\tool.exe";
        var checkedFiles=new List<string>();
        var ops=new ResolutionOperations
        {
            Directories=()=>new[]{@"C:\first",@"C:\good"},
            Exists=p=>{checkedFiles.Add(p);return true;},
            FullPath=p=>p==first?invalid:p,
            IsRemote=p=>p.StartsWith(@"\\",StringComparison.Ordinal),
            RegisteredApp=(_,_)=>throw new InvalidOperationException("No registry lookup after PATH match")
        };
        Assert.Equal(good,Resolve("tool.exe",ops));
        Assert.Equal(new[]{first,good},checkedFiles);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CanonicalRemotePolicyAppliesToChangedIdentity(bool allowRemote)
    {
        const string original=@"C:\first\tool.exe",canonical=@"\\server\share\tool.exe";
        var ops=new ResolutionOperations
        {
            Exists=_=>true,FullPath=_=>canonical,IsRemote=p=>p==canonical
        };
        Assert.Equal(allowRemote?canonical:null,Resolve(original,ops,remote:allowRemote));
    }

    [Fact]
    public void RejectedExactCanonicalNameStillAllowsPathextCandidate()
    {
        const string bare=@"C:\fixture\tool",good=bare+".exe";
        var probes=new List<string>();
        var ops=new ResolutionOperations
        {
            Exists=p=>{probes.Add(p);return true;},
            FullPath=p=>p==bare?"relative":p,
            IsRemote=_=>false,PathExtensions=()=>".EXE"
        };
        Assert.Equal(good,Resolve(bare,ops),ignoreCase:true);
        Assert.Equal(2,probes.Count);
        Assert.Equal(bare,probes[0]);
        Assert.Equal(good,probes[1],ignoreCase:true);
    }

    [Theory]
    [InlineData("bad\0path")]
    [InlineData("C:\\bad\0path")]
    [InlineData("Z:\\folder\0suffix")]
    public void MalformedDriveOrDirectoryIsNeverPassedToNativeCanonicalization(string path)
    {
        Assert.True(IsRemotePathCore(path,_=>throw new InvalidOperationException("No drive query")));
        Assert.Equal(path,WorkingDirectoryFromLiteral(path,@"C:\fixture\tool.exe",
            (_,_)=>throw new InvalidOperationException("No relative normalization")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t")]
    public void LiteralCapturedBlankPathDoesNotProbeOrExpand(string? path)
    {
        var ops=new ResolutionOperations
        {
            Exists=_=>throw new InvalidOperationException("No file"),
            Directories=()=>throw new InvalidOperationException("No PATH"),
            RegisteredApp=(_,_)=>throw new InvalidOperationException("No registry")
        };
        Assert.Null(ResolveWith(path,null,false,true,ops,pathIsNormalized:true));
    }

    [Theory]
    [InlineData("file:relative.exe")]
    [InlineData("FILE:relative.exe")]
    [InlineData("file:")]
    [InlineData("file:relative/path.exe")]
    public void MalformedFileUriCannotBeSearchedAsExecutableOrRegistryName(string configured)
    {
        var ops=new ResolutionOperations
        {
            Exists=_=>throw new InvalidOperationException("No file"),
            Directories=()=>throw new InvalidOperationException("No PATH"),
            RegisteredApp=(_,_)=>throw new InvalidOperationException("No registry"),
            IsRemote=_=>throw new InvalidOperationException("No drive"),
            FullPathRelative=(_,_)=>throw new InvalidOperationException("No relative normalization")
        };
        Assert.Null(Resolve(configured,ops,@"C:\fixture"));
    }

    [Theory]
    [InlineData("argument",false)]
    [InlineData("unsupported",false)]
    [InlineData("io",false)]
    [InlineData("denied",false)]
    [InlineData("security",false)]
    [InlineData("argument",true)]
    [InlineData("unsupported",true)]
    [InlineData("io",true)]
    [InlineData("denied",true)]
    [InlineData("security",true)]
    public void BrokenExactOrExtensionCandidateDoesNotMaskLaterPathextFile(string failure,bool canonicalFailure)
    {
        const string bare=@"C:\fixture\tool",bad=bare+".COM",good=bare+".EXE";
        var probes=new List<string>();
        var normalized=new List<string>();
        var ops=new ResolutionOperations
        {
            IsRemote=_=>false,
            PathExtensions=()=>".COM;.EXE",
            Exists=file=>
            {
                probes.Add(file);
                if(file==bad && !canonicalFailure)throw Failure(failure);
                return file!=bare;
            },
            FullPath=file=>
            {
                normalized.Add(file);
                if(file==bad)throw Failure(failure);
                return file;
            },
            Directories=()=>throw new InvalidOperationException("No PATH search for explicit absolute path"),
            RegisteredApp=(_,_)=>throw new InvalidOperationException("No registry lookup")
        };
        Assert.Equal(good,Resolve(bare,ops));
        Assert.Equal(new[]{bare,bad,good},probes);
        Assert.Equal(canonicalFailure?new[]{bad,good}:new[]{good},normalized);
    }

    [Theory]
    [InlineData("argument")]
    [InlineData("unsupported")]
    [InlineData("io")]
    [InlineData("denied")]
    [InlineData("security")]
    public void FailedExtensionlessFileDoesNotPreventExplicitPathextFallback(string failure)
    {
        const string bare=@"C:\fixture\tool",good=bare+".EXE";
        var probes=new List<string>();
        var ops=new ResolutionOperations
        {
            IsRemote=_=>false,PathExtensions=()=>".EXE",
            Exists=file=>{probes.Add(file);if(file==bare)throw Failure(failure);return file==good;},
            FullPath=file=>file
        };
        Assert.Equal(good,Resolve(bare,ops));
        Assert.Equal(new[]{bare,good},probes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExactExtensionlessFileDoesNotRequirePathextRead(bool absolute)
    {
        const string expected=@"C:\fixture\tool";
        var ops=new ResolutionOperations
        {
            IsRemote=_=>false,
            Directories=()=>new[]{@"C:\fixture"},
            Exists=p=>p==expected,
            FullPath=p=>p,
            PathExtensions=()=>throw new InvalidOperationException("Exact file does not require PATHEXT")
        };
        Assert.Equal(expected,Resolve(absolute?expected:"tool",ops));
    }

    [Theory]
    [InlineData("argument",true)]
    [InlineData("unsupported",true)]
    [InlineData("io",true)]
    [InlineData("denied",true)]
    [InlineData("security",true)]
    [InlineData("argument",false)]
    [InlineData("unsupported",false)]
    [InlineData("io",false)]
    [InlineData("denied",false)]
    [InlineData("security",false)]
    public void UnavailablePathextUsesStandardExtensionsAndReadsEnvironmentOnce(string failure,bool absolute)
    {
        const string expected=@"C:\good\tool.cmd";
        int reads=0;
        var probes=new List<string>();
        var ops=new ResolutionOperations
        {
            IsRemote=_=>false,Directories=()=>new[]{@"C:\missing",@"C:\good"},
            PathExtensions=()=>{reads++;throw Failure(failure);},
            Exists=p=>{probes.Add(p);return p==expected;},
            FullPath=p=>p,
            RegisteredApp=(_,_)=>throw new InvalidOperationException("No registry after resolution")
        };
        Assert.Equal(expected,Resolve(absolute?@"C:\good\tool":"tool",ops));
        Assert.Equal(1,reads);
        var expectedProbes=new List<string>();
        foreach(var root in absolute?new[]{@"C:\good"}:new[]{@"C:\missing",@"C:\good"})
            foreach(var ext in new[]{"",".exe",".com",".bat",".cmd"})expectedProbes.Add(root+@"\tool"+ext);
        Assert.Equal(expectedProbes,probes);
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
    public void DirectoryProviderFailureDoesNotMaskIndependentAppPathsRegistration(string failure,int stage)
    {
        const string registered=@"C:\registered\tool.exe";
        int registry=0;
        var probes=new List<string>();
        IEnumerable<string> Enumerate()
        {
            if(stage==1)throw Failure(failure);
            yield return @"C:\missing";
            throw Failure(failure);
        }
        var ops=new ResolutionOperations
        {
            Directories=()=>stage==0?throw Failure(failure):Enumerate(),
            Exists=p=>{probes.Add(p);return false;},
            IsRemote=_=>false,
            RegisteredApp=(name,remote)=>
            {
                registry++;
                Assert.Equal("tool.exe",name);
                Assert.False(remote);
                return registered;
            }
        };
        Assert.Equal(registered,Resolve("tool.exe",ops));
        Assert.Equal(1,registry);
        Assert.Equal(stage==2?new[]{@"C:\missing\tool.exe"}:Array.Empty<string>(),probes);
    }

    // d737b66 coverage: ResolveWith 66–70 and per-directory boundary 160.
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
    public void ExpectedResolutionBoundaryFailuresReturnUnresolvedOrContinueSearch(string failure,int stage)
    {
        const string good=@"C:\good\tool.exe";
        var probes=new List<string>();
        int registry=0;
        var ops=new ResolutionOperations
        {
            Directories=()=>stage==0?Array.Empty<string>():new[]{@"C:\bad",@"C:\good"},
            IsRemote=path=>path.StartsWith(@"C:\bad",StringComparison.Ordinal)
                ?throw Failure(failure):false,
            Exists=p=>{probes.Add(p);return p==good;},
            FullPath=p=>p,
            FullPathRelative=(_,_)=>throw Failure(failure),
            RegisteredApp=(_,_)=>{registry++;throw Failure(failure);}
        };
        var result=Resolve(stage==1?@".\tool.exe":"tool.exe",ops,@"C:\base");
        Assert.Equal(stage==2?good:null,result);
        Assert.Equal(stage==0?1:0,registry);
        Assert.Equal(stage==2?new[]{good}:Array.Empty<string>(),probes);
    }

    // d737b66 coverage: URI serialization guards 338/343–344/348–349.
    [Theory]
    [InlineData(@"\\server%literal%")]
    [InlineData("")]
    [InlineData("relative")]
    [InlineData(@"C:relative")]
    [InlineData("bad")]
    [InlineData(@"C:/folder%literal%")]
    public void MalformedCanonicalPickerPathCannotBecomeAFileUri(string canonical)
    {
        int canonicalizations=0;
        Assert.Throws<ArgumentException>(()=>FormatSelectedPathCore(@"C:\fixture%literal%",
            path=>{canonicalizations++;Assert.Equal(@"C:\fixture%literal%",path);return canonical;},
            _=>throw new InvalidOperationException("Malformed canonical path must not be decoded")));
        Assert.Equal(1,canonicalizations);
    }

    [Theory]
    [InlineData(@"C:\fixture%literal%",@"C:\other")]
    [InlineData(@"\\server\share\fixture%literal%",@"\\server\other\fixture%literal%")]
    [InlineData(@"C:\fixture%literal%","")]
    public void PickerUriMustDecodeToExactCanonicalIdentity(string canonical,string decoded)
    {
        int decodes=0;
        var error=Assert.Throws<ArgumentException>(()=>FormatSelectedPathCore(canonical,p=>p,uri=>
        {
            decodes++;
            Assert.StartsWith("file:",uri);
            return decoded;
        }));
        Assert.Contains("losslessly",error.Message);
        Assert.Equal(1,decodes);
    }

    [Theory]
    [InlineData(@".\tool.exe:stream")]
    [InlineData(@"sub\tool.exe:stream")]
    [InlineData(@"sub/tool.exe:stream")]
    [InlineData("file:///relative.exe")]
    [InlineData("file:///folder/tool.exe")]
    public void RelativeStreamOrDriveLessFileUriCannotReachFilesystemSearch(string path)
    {
        var ops=new ResolutionOperations
        {
            Exists=_=>throw new InvalidOperationException("No file"),
            IsRemote=_=>throw new InvalidOperationException("No drive"),
            FullPathRelative=(_,_)=>throw new InvalidOperationException("No relative normalization"),
            Directories=()=>throw new InvalidOperationException("No PATH"),
            RegisteredApp=(_,_)=>throw new InvalidOperationException("No registry")
        };
        Assert.Null(Resolve(path,ops,@"C:\fixture"));
    }

    [Fact]
    public void CapturedNullExplorerDirectoryCannotNormalizeRelativeExecutable()
    {
        var ops=new ResolutionOperations
        {
            FullPathRelative=(_,_)=>throw new InvalidOperationException("No captured base"),
            Exists=_=>throw new InvalidOperationException("No file"),
            Directories=()=>throw new InvalidOperationException("No PATH")
        };
        Assert.Null(ResolveWith(@".\tool.exe",null,false,true,ops,pathIsNormalized:true));
    }

    // d737b66 branch 182: expected I/O errors are recoverable; unexpected
    // programming failures must not silently become "executable not found".
    [Theory]
    [InlineData("exact-probe")]
    [InlineData("directory-provider")]
    [InlineData("directory-probe")]
    [InlineData("pathext")]
    [InlineData("registry")]
    public void UnexpectedResolutionFailuresAreNotClassifiedAsRecoverable(string stage)
    {
        var error=new InvalidOperationException("unexpected resolver failure");
        var ops=new ResolutionOperations
        {
            IsRemote=path=>stage=="directory-probe"?throw error:false,
            Exists=p=>stage=="exact-probe"?throw error:false,
            Directories=()=>stage=="directory-provider"?throw error:new[]{@"C:\fixture"},
            PathExtensions=()=>stage=="pathext"?throw error:".EXE",
            RegisteredApp=(_,_)=>stage=="registry"?throw error:null
        };
        string path=stage=="exact-probe"?@"C:\fixture\app.exe":stage=="pathext"?"app":"app.exe";
        Assert.Same(error,Assert.Throws<InvalidOperationException>(()=>Resolve(path,ops)));
    }

    // Exact d737b66 path serialization gap: distinguish a complete UNC
    // share / drive from a malformed canonicalizer result before decoding.
    [Theory]
    [InlineData(@"\\server\")]
    [InlineData(@"\\server\\folder%literal%")]
    [InlineData(@"\\\share\folder%literal%")]
    [InlineData(@"\\bad?server\share%literal%")]
    [InlineData(@"1:\folder%literal%")]
    [InlineData(@"?:\folder%literal%")]
    [InlineData("C:\\bad\0folder%literal%")]
    [InlineData(null)]
    public void InvalidCanonicalPickerIdentityIsRejectedBeforeUriDecoder(string? canonical)
    {
        const string selected=@"C:\fixture%literal%";
        Assert.Throws<ArgumentException>(()=>FormatSelectedPathCore(selected,
            _=>canonical!,_=>throw new InvalidOperationException("No decoding of invalid canonical identity")));
    }

    [Theory]
    [InlineData(@"\\server\share%literal%", "file://server/share%25literal%25")]
    [InlineData(@"\\server\share\folder%literal%", "file://server/share/folder%25literal%25")]
    [InlineData(@"C:\folder%literal%", "file:///C:/folder%25literal%25")]
    public void CompletePickerIdentitySerializesAllLiteralSegmentsBeforeRoundTripCheck(string path,string expected)
    {
        int decodes=0;
        Assert.Equal(expected,FormatSelectedPathCore(path,p=>p,uri=>
        {
            decodes++;
            Assert.Equal(expected,uri);
            return path;
        }));
        Assert.Equal(1,decodes);
    }
}
