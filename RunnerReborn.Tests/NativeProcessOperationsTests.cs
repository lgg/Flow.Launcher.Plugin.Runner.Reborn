using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;
using static Flow.Launcher.Plugin.Runner.Reborn.Services.WindowPlacementService;

namespace RunnerReborn.Tests;

public class NativeProcessOperationsTests
{
    private static readonly IntPtr Handle=new(123);
    private static readonly DateTime Created=new(2025,1,1,0,0,0,DateTimeKind.Utc);

    private sealed class Fixture
    {
        public IntPtr Opened=Handle;
        public bool TimeSuccess=true;
        public string? Path=@"C:\fixture\app.exe";
        public string? Family="Microsoft.WindowsTerminal_8wekyb3d8bbwe";
        public int FirstImageError,SecondImageError,PackageProbeError=122,PackageReadError;
        public uint PackageLength=64;
        public bool ThrowImage,ThrowTime;
        public List<uint> Opens=new();
        public List<IntPtr> Closes=new();
        public List<int> ImageSizes=new();
        public List<uint> PackageSizes=new();
        public ProcessOperations Ops()=>new()
        {
            Open=pid=>{Opens.Add(pid);return Opened;},
            Close=h=>Closes.Add(h),
            Times=h=>
            {
                Assert.Equal(Handle,h);
                if(ThrowTime)throw new Win32Exception(5);
                return (TimeSuccess,Created.ToFileTimeUtc());
            },
            ImageName=(IntPtr h,StringBuilder name,ref int length)=>
            {
                Assert.Equal(Handle,h);
                Assert.Equal(name.Capacity,length);
                ImageSizes.Add(length);
                if(ThrowImage)throw new Win32Exception(5);
                int error=ImageSizes.Count==1?FirstImageError:SecondImageError;
                if(error!=0 || Path==null)return(false,error==0?5:error);
                name.Append(Path);
                length=Path.Length;
                return(true,0);
            },
            PackageName=(IntPtr h,ref uint length,StringBuilder? name)=>
            {
                Assert.Equal(Handle,h);
                PackageSizes.Add(length);
                if(name==null){length=PackageLength;return PackageProbeError;}
                if(PackageReadError==0)
                {
                    if(Family!=null)name.Append(Family);
                    length=(uint)name.Length+1;
                }
                return PackageReadError;
            }
        };
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void NonpositivePidNeverOpensProcess(int pid)
    {
        var f=new Fixture();
        Assert.Equal(0,ReadCreationTimeCore(pid,f.Ops()));
        Assert.Empty(f.Opens);
        Assert.Empty(f.Closes);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("times")]
    [InlineData("success")]
    public void ReadCreationTimeAlwaysClosesSuccessfullyOpenedHandle(string mode)
    {
        var f=new Fixture{Opened=mode=="open"?IntPtr.Zero:Handle,TimeSuccess=mode!="times"};
        Assert.Equal(mode=="success"?Created.Ticks:0,ReadCreationTimeCore(42,f.Ops()));
        Assert.Equal(42u,Assert.Single(f.Opens));
        if(mode=="open")Assert.Empty(f.Closes);
        else Assert.Equal(Handle,Assert.Single(f.Closes));
        Assert.Empty(f.ImageSizes);
    }

    [Fact] public void CreationTimeExceptionStillClosesHandle()
    {
        var f=new Fixture{ThrowTime=true};
        Assert.Throws<Win32Exception>(()=>ReadCreationTimeCore(42,f.Ops()));
        Assert.Equal(Handle,Assert.Single(f.Closes));
    }

    [Theory]
    [InlineData("open")]
    [InlineData("times")]
    public void InaccessibleProcessCannotSupplyIdentity(string mode)
    {
        var f=new Fixture{Opened=mode=="open"?IntPtr.Zero:Handle,TimeSuccess=mode!="times"};
        var id=ProcessIdentityCore(42,f.Ops());
        Assert.Equal(0,id.Started);
        Assert.Null(id.Path);
        Assert.Null(id.PackageFamily);
        Assert.Empty(f.ImageSizes);
        Assert.Empty(f.PackageSizes);
        Assert.Equal(mode=="open"?0:1,f.Closes.Count);
    }

    [Fact] public void OrdinaryExecutableDoesNotQueryPackageFamily()
    {
        var f=new Fixture();
        var id=ProcessIdentityCore(42,f.Ops());
        Assert.Equal(Created.Ticks,id.Started);
        Assert.Equal(f.Path,id.Path);
        Assert.Null(id.PackageFamily);
        Assert.Equal(1024,Assert.Single(f.ImageSizes));
        Assert.Empty(f.PackageSizes);
        Assert.Equal(Handle,Assert.Single(f.Closes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ImageBufferRetryOnlyOccursForInsufficientBuffer(bool secondFails)
    {
        var f=new Fixture{FirstImageError=122,SecondImageError=secondFails?5:0};
        var id=ProcessIdentityCore(42,f.Ops());
        Assert.Equal(new[]{1024,32768},f.ImageSizes);
        Assert.Equal(secondFails?null:f.Path,id.Path);
        Assert.Equal(secondFails?f.Family:null,id.PackageFamily);
        Assert.Equal(Created.Ticks,id.Started);
        Assert.Equal(Handle,Assert.Single(f.Closes));
    }

    [Theory]
    [InlineData(@"D:\WindowsApps\WindowsTerminal.exe")]
    [InlineData(@"D:\WindowsApps\WINDOWSTERMINAL.EXE")]
    [InlineData(null)]
    public void TerminalOrUnavailableImageUsesPackageIdentity(string? path)
    {
        var f=new Fixture{Path=path};
        var id=ProcessIdentityCore(42,f.Ops());
        Assert.Equal(path,id.Path);
        Assert.Equal(f.Family,id.PackageFamily);
        Assert.Equal(new uint[]{0,64},f.PackageSizes);
        Assert.Equal(Handle,Assert.Single(f.Closes));
    }

    [Theory]
    [InlineData(5,64,0,1)]
    [InlineData(122,0,0,1)]
    [InlineData(122,1024,0,1)]
    [InlineData(122,64,5,2)]
    public void InvalidPackageProbeOrReadCannotSupplyFamily(int probe,uint length,int read,int calls)
    {
        var f=new Fixture{Path=null,PackageProbeError=probe,PackageLength=length,PackageReadError=read};
        var id=ProcessIdentityCore(42,f.Ops());
        Assert.Null(id.PackageFamily);
        Assert.Equal(Created.Ticks,id.Started);
        Assert.Equal(calls,f.PackageSizes.Count);
        Assert.Equal(Handle,Assert.Single(f.Closes));
    }

    [Fact] public void ProcessIdentityClosesHandleEvenWhenNativeAdapterThrows()
    {
        var f=new Fixture{ThrowImage=true};
        Assert.Throws<Win32Exception>(()=>ProcessIdentityCore(42,f.Ops()));
        Assert.Equal(Handle,Assert.Single(f.Closes));
    }

    [Theory]
    [InlineData(18,true)]
    [InlineData(5,false)]
    [InlineData(0,false)]
    public void ProcessSnapshotReturnsOnlyCompleteParentMap(int finalError,bool complete)
    {
        int nextCalls=0;
        var closes=new List<IntPtr>();
        var map=ProcessParentsCore(()=>Handle,
            (IntPtr h,ref ProcessEntry entry)=>
            {
                Assert.Equal(Handle,h);
                Assert.Equal((uint)Marshal.SizeOf<ProcessEntry>(),entry.Size);
                entry.ProcessId=10;entry.ParentId=1;return true;
            },
            (IntPtr h,ref ProcessEntry entry)=>
            {
                Assert.Equal(Handle,h);
                if(++nextCalls==1){entry.ProcessId=11;entry.ParentId=10;return(true,0);}
                return(false,finalError);
            },closes.Add);
        if(complete)
        {
            Assert.NotNull(map);
            Assert.Equal(2,map!.Count);
            Assert.Equal(1,map[10]);
            Assert.Equal(10,map[11]);
        }
        else Assert.Null(map);
        Assert.Equal(2,nextCalls);
        Assert.Equal(Handle,Assert.Single(closes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProcessSnapshotOpenOrFirstFailureDoesNotReadNext(bool openFails)
    {
        var closes=new List<IntPtr>();
        Assert.Null(ProcessParentsCore(()=>openFails?new IntPtr(-1):Handle,
            (IntPtr h,ref ProcessEntry entry)=>false,
            (IntPtr h,ref ProcessEntry entry)=>throw new InvalidOperationException("No next entry"),closes.Add));
        Assert.Equal(openFails?0:1,closes.Count);
    }

    [Fact] public void ProcessSnapshotAdapterExceptionStillClosesHandle()
    {
        var closes=new List<IntPtr>();
        Assert.Throws<InvalidOperationException>(()=>ProcessParentsCore(()=>Handle,
            (IntPtr h,ref ProcessEntry entry)=>true,
            (IntPtr h,ref ProcessEntry entry)=>throw new InvalidOperationException("fixture"),closes.Add));
        Assert.Equal(Handle,Assert.Single(closes));
    }

    [Fact] public void ProcessIdentityWithoutValidCreationTimeNeverReadsImageOrPackageEvenOnRepeatedCalls()
    {
        var f=new Fixture{TimeSuccess=false};
        var ops=f.Ops();
        Assert.Equal((0L,(string?)null,(string?)null),ProcessIdentityCore(42,ops));
        Assert.Equal((0L,(string?)null,(string?)null),ProcessIdentityCore(43,ops));
        Assert.Equal(new uint[]{42,43},f.Opens);
        Assert.Equal(new[]{Handle,Handle},f.Closes);
        Assert.Empty(f.ImageSizes);
        Assert.Empty(f.PackageSizes);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(long.MinValue)]
    [InlineData(long.MaxValue)]
    public void InvalidNativeCreationTimeCannotAuthorizeWindowIdentity(long fileTime)
    {
        var closed=new List<IntPtr>();
        int images=0,packages=0;
        var ops=new ProcessOperations
        {
            Open=_=>Handle, Close=closed.Add, Times=_=>(true,fileTime),
            ImageName=(IntPtr h,System.Text.StringBuilder name,ref int length)=>{images++;return (true,0);},
            PackageName=(IntPtr h,ref uint length,System.Text.StringBuilder? name)=>{packages++;return 0;}
        };
        Assert.Equal(0L,ReadCreationTimeCore(42,ops));
        Assert.Equal((0L,(string?)null,(string?)null),ProcessIdentityCore(42,ops));
        Assert.Equal(new[]{Handle,Handle},closed);
        Assert.Equal(0,images);
        Assert.Equal(0,packages);
    }

    [Theory]
    [InlineData(1L)]
    [InlineData(116444736000000000L)]
    [InlineData(2650467743999999999L)]
    public void ValidNativeCreationTimeUsesIdenticalTicksInBothReaders(long fileTime)
    {
        var closed=new List<IntPtr>();
        var ops=new ProcessOperations
        {
            Open=_=>Handle, Close=closed.Add, Times=_=>(true,fileTime),
            ImageName=(IntPtr h,System.Text.StringBuilder name,ref int length)=>
            {name.Append(@"C:\fixture\app.exe");length=name.Length;return (true,0);},
            PackageName=(IntPtr h,ref uint length,System.Text.StringBuilder? name)=>
                throw new InvalidOperationException("Ordinary executable must not probe package family")
        };
        long expected=DateTime.FromFileTimeUtc(fileTime).Ticks;
        Assert.Equal(expected,ReadCreationTimeCore(42,ops));
        Assert.Equal((expected,@"C:\fixture\app.exe",(string?)null),ProcessIdentityCore(42,ops));
        Assert.Equal(new[]{Handle,Handle},closed);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2147483648u)]
    [InlineData(uint.MaxValue)]
    public void InvalidProcessIdentityPidIsRejectedBeforeOpening(uint pid)
    {
        var f=new Fixture();
        Assert.Equal((0L,(string?)null,(string?)null),ProcessIdentityCore(pid,f.Ops()));
        Assert.Empty(f.Opens);
        Assert.Empty(f.Closes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidNativeProcessHandleNeverReachesReadOrClose(int value)
    {
        var f=new Fixture{Opened=new IntPtr(value)};
        Assert.Equal(0L,ReadCreationTimeCore(42,f.Ops()));
        Assert.Equal((0L,(string?)null,(string?)null),ProcessIdentityCore(42,f.Ops()));
        Assert.Equal(new uint[]{42,42},f.Opens);
        Assert.Empty(f.Closes);
        Assert.Empty(f.ImageSizes);
        Assert.Empty(f.PackageSizes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidSnapshotHandleNeverReachesEntryReadersOrClose(int value)
        => Assert.Null(ProcessParentsCore(()=>new IntPtr(value),
            (IntPtr h,ref ProcessEntry e)=>throw new InvalidOperationException("No first entry"),
            (IntPtr h,ref ProcessEntry e)=>throw new InvalidOperationException("No next entry"),
            _=>throw new InvalidOperationException("No acquired handle")));

    [Theory]
    [InlineData("pid",false)]
    [InlineData("pid",true)]
    [InlineData("parent",false)]
    [InlineData("parent",true)]
    [InlineData("duplicate",true)]
    public void InvalidProcessEntryInvalidatesEntireParentSnapshot(string mode,bool later)
    {
        var closes=new List<IntPtr>();
        int nextCalls=0;
        void Set(ref ProcessEntry e,bool malformed)
        {
            e.ProcessId=malformed?(mode=="pid"?uint.MaxValue:mode=="duplicate"?10u:11u):10u;
            e.ParentId=malformed&&mode=="parent"?uint.MaxValue:1u;
        }
        var result=ProcessParentsCore(()=>Handle,
            (IntPtr h,ref ProcessEntry e)=>{Set(ref e,!later);return true;},
            (IntPtr h,ref ProcessEntry e)=>
            {
                nextCalls++;
                if(nextCalls==1 && later){Set(ref e,true);return (true,0);}
                return(false,18);
            },closes.Add);
        Assert.Null(result);
        Assert.Equal(later?1:0,nextCalls);
        Assert.Equal(Handle,Assert.Single(closes));
    }

    [Fact]
    public void IdleProcessAndMaximumRepresentablePidDoNotInvalidateParentMap()
    {
        int calls=0;
        var closes=new List<IntPtr>();
        var result=ProcessParentsCore(()=>Handle,
            (IntPtr h,ref ProcessEntry e)=>{e.ProcessId=0;e.ParentId=0;return true;},
            (IntPtr h,ref ProcessEntry e)=>
            {
                if(++calls==1){e.ProcessId=int.MaxValue;e.ParentId=0;return(true,0);}
                return(false,18);
            },closes.Add);
        Assert.NotNull(result);
        Assert.Equal(2,result!.Count);
        Assert.Equal(0,result[0]);
        Assert.Equal(0,result[int.MaxValue]);
        Assert.Equal(Handle,Assert.Single(closes));
    }

    [Theory]
    [InlineData("",false)]
    [InlineData("",true)]
    [InlineData(" ",false)]
    [InlineData(" ",true)]
    [InlineData("relative.exe",false)]
    [InlineData("relative.exe",true)]
    [InlineData("C:relative.exe",false)]
    [InlineData("C:relative.exe",true)]
    [InlineData("C:\\bad\0.exe",false)]
    [InlineData("C:\\bad\0.exe",true)]
    public void MalformedImageNameCannotSupplyExecutableIdentityEvenOnRetry(string path,bool retry)
    {
        var f=new Fixture{Path=path,FirstImageError=retry?122:0};
        var id=ProcessIdentityCore(42,f.Ops());
        Assert.Equal(Created.Ticks,id.Started);
        Assert.Null(id.Path);
        Assert.Equal(f.Family,id.PackageFamily);
        Assert.Equal(retry?new[]{1024,32768}:new[]{1024},f.ImageSizes);
        Assert.Equal(Handle,Assert.Single(f.Closes));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Microsoft.WindowsTerminal_8wekyb3d8bbwe\0")]
    public void MalformedPackageFamilyIsNotReturnedAsPositiveIdentity(string family)
    {
        var f=new Fixture{Path=null,Family=family};
        var id=ProcessIdentityCore(42,f.Ops());
        Assert.Equal(Created.Ticks,id.Started);
        Assert.Null(id.Path);
        Assert.Null(id.PackageFamily);
        Assert.Equal(new uint[]{0,64},f.PackageSizes);
        Assert.Equal(Handle,Assert.Single(f.Closes));
    }

    [Theory]
    [InlineData("exited")]
    [InlineData("running")]
    [InlineData("invalid")]
    [InlineData("win32")]
    public void RootProcessExitQueryCannotTreatInaccessibleProcessAsExited(string mode)
    {
        using var process=new System.Diagnostics.Process();
        bool result=ProcessHasExitedCore(process,p=>
        {
            Assert.Same(process,p);
            return mode switch
            {
                "invalid"=>throw new InvalidOperationException("fixture"),
                "win32"=>throw new Win32Exception(5),
                _=>mode=="exited"
            };
        });
        Assert.Equal(mode=="exited",result);
        Assert.True(ProcessHasExitedCore(null,_=>throw new InvalidOperationException("No process")));
    }

    [Theory]
    [InlineData("success")]
    [InlineData("failed")]
    [InlineData("zero")]
    [InlineData("invalid")]
    [InlineData("win32")]
    public void RootCreationIdentityUsesOnlyOriginalProcessObservation(string mode)
    {
        using var process=new System.Diagnostics.Process();
        int reads=0;
        long actual=StartedCore(process,p=>
        {
            reads++;
            Assert.Same(process,p);
            return mode switch
            {
                "invalid"=>throw new InvalidOperationException("fixture"),
                "win32"=>throw new Win32Exception(5),
                "failed"=>(false,Created.ToFileTimeUtc()),
                "zero"=>(true,0L),
                _=>(true,Created.ToFileTimeUtc())
            };
        });
        Assert.Equal(mode=="success"?Created.Ticks:0L,actual);
        Assert.Equal(1,reads);
    }

    [Fact]
    public void InvalidNativeWindowHandleHasNoClassIdentity()
        => Assert.Null(ReadClassName(IntPtr.Zero));

    [Theory]
    [InlineData("zero",false)]
    [InlineData("negative",false)]
    [InlineData("short",false)]
    [InlineData("long",false)]
    [InlineData("capacity",false)]
    [InlineData("overflow",false)]
    [InlineData("valid",false)]
    [InlineData("zero",true)]
    [InlineData("negative",true)]
    [InlineData("short",true)]
    [InlineData("long",true)]
    [InlineData("capacity",true)]
    [InlineData("overflow",true)]
    [InlineData("valid",true)]
    public void ProcessImageLengthMustMatchNativeTextInInitialAndRetryBuffers(string kind,bool retry)
    {
        const string path=@"C:\fixture\app.exe";
        int calls=0,packages=0;
        var closes=new List<IntPtr>();
        var ops=new ProcessOperations
        {
            Open=_=>Handle,Close=closes.Add,Times=_=>(true,Created.ToFileTimeUtc()),
            ImageName=(IntPtr h,StringBuilder name,ref int length)=>
            {
                calls++;
                if(retry && calls==1)return(false,122);
                int capacity=length;
                name.Append(path);
                length=kind switch
                {
                    "zero"=>0,"negative"=>-1,"short"=>path.Length-1,
                    "long"=>path.Length+1,"capacity"=>capacity,
                    "overflow"=>int.MaxValue,_=>path.Length
                };
                return(true,0);
            },
            PackageName=(IntPtr h,ref uint length,StringBuilder? name)=>{packages++;return 5;}
        };
        var id=ProcessIdentityCore(42,ops);
        Assert.Equal(Created.Ticks,id.Started);
        Assert.Equal(kind=="valid"?path:null,id.Path);
        Assert.Null(id.PackageFamily);
        Assert.Equal(retry?2:1,calls);
        Assert.Equal(kind=="valid"?0:1,packages);
        Assert.Equal(Handle,Assert.Single(closes));
    }

    [Theory]
    [InlineData("zero")]
    [InlineData("short")]
    [InlineData("long")]
    [InlineData("capacity")]
    [InlineData("overflow")]
    [InlineData("valid")]
    public void PackageIdentityRequiresMatchingNativeLengthIncludingTerminator(string kind)
    {
        const string family="Microsoft.WindowsTerminal_8wekyb3d8bbwe";
        var closes=new List<IntPtr>();
        int reads=0;
        var ops=new ProcessOperations
        {
            Open=_=>Handle,Close=closes.Add,Times=_=>(true,Created.ToFileTimeUtc()),
            ImageName=(IntPtr h,StringBuilder text,ref int length)=>(false,5),
            PackageName=(IntPtr h,ref uint length,StringBuilder? name)=>
            {
                reads++;
                if(name==null){length=64;return 122;}
                name.Append(family);
                length=kind switch
                {
                    "zero"=>0u,"short"=>(uint)family.Length,
                    "long"=>(uint)family.Length+2,"capacity"=>64u,
                    "overflow"=>uint.MaxValue,_=>(uint)family.Length+1
                };
                return 0;
            }
        };
        var id=ProcessIdentityCore(42,ops);
        Assert.Equal(Created.Ticks,id.Started);
        Assert.Null(id.Path);
        Assert.Equal(kind=="valid"?family:null,id.PackageFamily);
        Assert.Equal(2,reads);
        Assert.Equal(Handle,Assert.Single(closes));
    }
}
