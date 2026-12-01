using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;
using static Flow.Launcher.Plugin.Runner.Reborn.Services.WindowPlacementService;

namespace RunnerReborn.Tests;

public class MonitorGeometryMatrixTests
{
    private static Rect R(int l,int t,int r,int b)=>new(){Left=l,Top=t,Right=r,Bottom=b};
    private static readonly IntPtr Source=new(11), Destination=new(12), OldDpi=new(44);
    private static readonly Window Candidate=new(new IntPtr(101),42,123,@"C:\fixture.exe","Main");

    // Four relative desktop layouts, different taskbar/work-area offsets,
    // normal/minimized/maximized windows, and in-bounds/oversized/offscreen
    // geometry. These adapters never move an actual window.
    [Theory]
    [InlineData(0,1,0)]
    [InlineData(0,1,1)]
    [InlineData(0,1,2)]
    [InlineData(0,2,0)]
    [InlineData(0,2,1)]
    [InlineData(0,2,2)]
    [InlineData(0,3,0)]
    [InlineData(0,3,1)]
    [InlineData(0,3,2)]
    [InlineData(1,1,0)]
    [InlineData(1,1,1)]
    [InlineData(1,1,2)]
    [InlineData(1,2,0)]
    [InlineData(1,2,1)]
    [InlineData(1,2,2)]
    [InlineData(1,3,0)]
    [InlineData(1,3,1)]
    [InlineData(1,3,2)]
    [InlineData(2,1,0)]
    [InlineData(2,1,1)]
    [InlineData(2,1,2)]
    [InlineData(2,2,0)]
    [InlineData(2,2,1)]
    [InlineData(2,2,2)]
    [InlineData(2,3,0)]
    [InlineData(2,3,1)]
    [InlineData(2,3,2)]
    [InlineData(3,1,0)]
    [InlineData(3,1,1)]
    [InlineData(3,1,2)]
    [InlineData(3,2,0)]
    [InlineData(3,2,1)]
    [InlineData(3,2,2)]
    [InlineData(3,3,0)]
    [InlineData(3,3,1)]
    [InlineData(3,3,2)]
    public void MovingWindowPreservesStateAndFitsPhysicalWorkArea(int layout,int state,int geometry)
    {
        var (sx,sy,tx,ty,sl,st,tl,tt)=layout switch
        {
            0=>(0,0,-1280,0,40,0,0,64),
            1=>(-1920,0,0,0,0,40,80,0),
            2=>(0,-1080,0,0,20,20,40,32),
            _=>(0,0,1920,-1024,0,0,0,0)
        };
        var source=new MonitorInfo
        {
            Bounds=R(sx,sy,sx+1920,sy+1080),
            Work=R(sx+sl,sy+st,sx+sl+1880,sy+st+1040)
        };
        var target=new MonitorInfo
        {
            Bounds=R(tx,ty,tx+1280,ty+1024),
            Work=R(tx+tl,ty+tt,tx+tl+1200,ty+tt+960)
        };
        // Expected destination offsets/dimensions are fixed independently
        // for the three chosen rectangles; no production geometry oracle.
        var (dx,dy,w,h,ex,ey,ew,eh)=geometry switch
        {
            0=>(100,120,600,400,100,120,600,400),
            1=>(10,10,1500,1200,0,0,1200,960),
            _=>(-50,900,500,300,0,660,500,300)
        };
        var physical=R(source.Work.Left+dx,source.Work.Top+dy,
            source.Work.Left+dx+w,source.Work.Top+dy+h);
        var workspace=R(physical.Left-sl,physical.Top-st,physical.Right-sl,physical.Bottom-st);
        var expected=R(target.Work.Left+ex,target.Work.Top+ey,
            target.Work.Left+ex+ew,target.Work.Top+ey+eh);
        int identityChecks=0,rectangleReads=0,writes=0;
        var dpi=new List<IntPtr>();
        var ops=new MoveOperations
        {
            SetDpi=value=>{dpi.Add(value);return OldDpi;},
            StillSame=w=>{Assert.Equal(Candidate,w);identityChecks++;return true;},
            Resolve=_=>Destination,
            MonitorForWindow=(handle,_)=>{Assert.Equal(Candidate.Handle,handle);return Source;},
            MonitorInfo=(IntPtr handle,out MonitorInfo info)=>
            {
                Assert.True(handle==Source||handle==Destination);
                info=handle==Source?source:target;return true;
            },
            GetPlacement=(IntPtr handle,ref Placement placement)=>
            {
                Assert.Equal(Candidate.Handle,handle);
                Assert.Equal(Marshal.SizeOf<Placement>(),placement.Length);
                placement.ShowCmd=state;placement.Flags=2;placement.Normal=workspace;return true;
            },
            Minimized=_=>state==2,Maximized=_=>state==3,
            GetRect=(IntPtr handle,out Rect rect)=>
            {rectangleReads++;rect=physical;return true;},
            SetPosition=(handle,after,x,y,width,height,flags)=>
            {
                writes++;
                Assert.Equal(1,state);Assert.Equal(Candidate.Handle,handle);
                Assert.Equal(IntPtr.Zero,after);
                Assert.Equal(0x4014u,flags);
                Assert.Equal(expected,R(x,y,x+width,y+height));return true;
            },
            SetPlacement=(IntPtr handle,ref Placement placement)=>
            {
                writes++;
                Assert.NotEqual(1,state);Assert.Equal(Candidate.Handle,handle);
                Assert.Equal(state,placement.ShowCmd);Assert.Equal(6,placement.Flags);
                Assert.Equal(R(expected.Left-tl,expected.Top-tt,expected.Right-tl,expected.Bottom-tt),
                    placement.Normal);
                return true;
            }
        };
        Assert.True(TryMoveCore(Candidate,"fixture",ops));
        Assert.Equal(2,identityChecks);
        Assert.Equal(state==1?1:0,rectangleReads);
        Assert.Equal(1,writes);
        Assert.Equal(new[]{new IntPtr(-4),OldDpi},dpi);
    }
}
