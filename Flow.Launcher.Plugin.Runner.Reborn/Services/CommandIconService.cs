using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

internal static class CommandIconService
{
    private const int MaxImageBytes = 16 * 1024 * 1024;
    private const int MaximumIconPixels=4096*4096;
    private const int StoredIconSize=512;
    private static readonly AutomaticIconCache AutomaticCache = new();
    private static readonly QueryIconWork QueryIcons=new();
    private static string? _storageDirectory;
    private static readonly IconValidationCache Validation = new();

    internal sealed class IconValidationCache
    {
        private readonly object _gate=new();
        private readonly Dictionary<string,(long Length,long WriteTicks,bool Valid,long Sequence,long Expires)> _entries =
            new(StringComparer.OrdinalIgnoreCase);
        private long _generation;
        private long _sequence;
        private readonly Func<long> _clock;
        internal const long ValidLifetimeMs=15000, InvalidLifetimeMs=2000;

        internal IconValidationCache(Func<long>? clock=null) => _clock=clock ?? (()=>Environment.TickCount64);

        internal void Clear()
        {
            lock (_gate) { _generation++; _entries.Clear(); }
        }
        internal void Invalidate(string path)
        {
            lock (_gate) { _generation++; _entries.Remove(path); }
        }

        internal bool IsValid(string path,long length,long writeTicks,Func<string,bool> load)
        {
            long generation,sequence;
            long now=_clock();
            lock (_gate)
            {
                if (_entries.TryGetValue(path,out var cached) &&
                    cached.Length==length && cached.WriteTicks==writeTicks && now<cached.Expires)
                    return cached.Valid;
                generation=_generation;
                sequence=++_sequence;
            }
            bool valid=load(path); // Never hold the cache lock while decoding.
            lock (_gate)
            {
                // Invalidation may have repaired or replaced this file while
                // the decoder ran. Do not republish the obsolete observation.
                if (generation==_generation &&
                    (!_entries.TryGetValue(path,out var latest) || latest.Sequence<sequence))
                {
                    // Updating an existing path does not consume another
                    // slot. Eviction invalidates older in-flight observations.
                    if (_entries.Count>=128 && !_entries.ContainsKey(path))
                    { _generation++; _entries.Clear(); }
                    // Metadata alone cannot distinguish every external repair,
                    // sharing violation or replacement with identical timestamps.
                    _entries[path]=(length,writeTicks,valid,sequence,now+(valid?ValidLifetimeMs:InvalidLifetimeMs));
                }
            }
            return valid;
        }
    }

    public static void ConfigureStorage(string? directory)
    {
        _storageDirectory = directory;
        Validation.Clear();
        AutomaticCache.Clear();
        QueryIcons.Invalidate();
    }

    public const string DefaultIcon = "Images/reborn.png";
    private static string PluginDirectory => Path.GetDirectoryName(typeof(CommandIconService).Assembly.Location)!;

    public static string Resolve(Command command)
    {
        if (command.IconMode == CommandIconMode.Default) return DefaultIcon;
        if (command.IconMode == CommandIconMode.Custom)
            return ResolveCustom(command.CustomIconPath) ?? DefaultIcon;
        // Search results must not wait on offline UNC paths or network PATH entries.
        // Actual command execution always resolves again with remote access allowed.
        return AutomaticCache.Resolve(command,Environment.TickCount64,
            (path,directory)=>ExecutablePathResolver.Resolve(path,directory,allowRemote:false),
            AppExecutionAliasIcon.Resolve);
    }

    internal static Task<string> ResolveForQueryAsync(Command command,CancellationToken token)
    {
        if(command.IconMode==CommandIconMode.Default)return Task.FromResult(DefaultIcon);
        return QueryIcons.ResolveAsync(command,Resolve,token);
    }

    // Only four outstanding filesystem/WinRT resolutions across all queries.
    // Cancellation stops the waiter, not an already executing native call.
    internal sealed class QueryIconWork
    {
        private readonly object _gate=new();
        private readonly Dictionary<(CommandIconMode Mode,string? Path,string? Directory,string? Custom),
            (Task<string> Work,long Started,long Generation)> _work=new();
        private long _generation;
        internal void Invalidate(){lock(_gate)_generation++;}
        internal async Task<string> ResolveAsync(Command command,Func<Command,string> resolve,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var key=(command.IconMode,command.Path,command.WorkingDirectory,command.CustomIconPath);
            Task<string> task;
            lock(_gate)
            {
                var now=Environment.TickCount64;
                foreach(var old in _work.Where(x=>x.Value.Work.IsCompleted &&
                    (x.Value.Generation!=_generation || now-x.Value.Started>=2000)).Select(x=>x.Key).ToArray())
                    _work.Remove(old);
                if(_work.TryGetValue(key,out var existing))
                {
                    if(existing.Generation!=_generation)return DefaultIcon;
                    task=existing.Work;
                }
                else
                {
                    if(_work.Count(x=>!x.Value.Work.IsCompleted)>=4)return DefaultIcon;
                    if(_work.Count>=256)
                    {
                        var oldest=_work.Where(x=>x.Value.Work.IsCompleted).OrderBy(x=>x.Value.Started).First();
                        _work.Remove(oldest.Key);
                    }
                    var snapshot=command.Snapshot();
                    task=Task.Run(()=>{
                        try{return resolve(snapshot);}
                        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException or System.Security.SecurityException)
                        {return DefaultIcon;}
                    });
                    _work[key]=(task,now,_generation);
                }
            }
            return await task.WaitAsync(token).ConfigureAwait(false);
        }
    }

    internal sealed class AutomaticIconCache
    {
        private readonly object _gate=new();
        private readonly Dictionary<(string Path,string Directory),(long Expires,string Icon,long Sequence)> _entries=new();
        private long _generation;
        private long _sequence;

        internal void Clear()
        {
            lock (_gate) { _generation++; _entries.Clear(); }
        }

        internal string Resolve(Command command,long now,Func<string?,string?,string?> resolve,Func<string,string>? localIcon=null)
        {
            var configuredPath=command.Path;
            var configuredDirectory=command.WorkingDirectory;
            var key=(configuredPath ?? "",configuredDirectory ?? "");
            long generation,sequence;
            lock (_gate)
            {
                if (_entries.TryGetValue(key,out var cached) && now<cached.Expires) return cached.Icon;
                generation=_generation;
                sequence=++_sequence;
            }
            // Resolve the same captured text used to form the cache key.
            var path=resolve(configuredPath,configuredDirectory);
            string icon=path==null ? DefaultIcon : ExecutablePathResolver.IsUrl(path) ? "Images/globe.png" :
                localIcon?.Invoke(path) ?? path;
            lock (_gate)
            {
                if (generation==_generation &&
                    (!_entries.TryGetValue(key,out var latest) || latest.Sequence<sequence))
                {
                    if (_entries.Count>=256 && !_entries.ContainsKey(key))
                    { _generation++; _entries.Clear(); }
                    _entries[key]=(now+15000,icon,sequence);
                }
            }
            return icon;
        }
    }

    internal sealed class IconPathOperations
    {
        internal Func<string,string> FullPath {get;init;} = Path.GetFullPath;
        internal Func<string,bool> IsRemote {get;init;} = ExecutablePathResolver.IsRemotePath;
        internal Func<string,bool> Exists {get;init;} = File.Exists;
    }

    private static readonly IconPathOperations NativePaths=new();

    private static string? FindCustomPath(string? configured,bool allowRemote,bool literal=false) =>
        FindCustomPathCore(configured,allowRemote,literal,_storageDirectory ?? PluginDirectory,NativePaths);

    internal static string? FindCustomPathCore(string? configured,bool allowRemote,bool literal,
        string directory,IconPathOperations ops)
    {
        try
        {
            var path=literal ? configured ?? "" : ExecutablePathResolver.NormalizeDirectory(configured);
            if (string.IsNullOrEmpty(path) || path.IndexOf('\0')>=0 || ExecutablePathResolver.IsUrl(path)) return null;
            if (!Path.IsPathFullyQualified(path))
            {
                if (Path.IsPathRooted(path)) return null;
                // Do not turn a malformed profile directory into a cwd-relative lookup.
                if (string.IsNullOrWhiteSpace(directory) || directory.IndexOf('\0')>=0 ||
                    !Path.IsPathFullyQualified(directory)) return null;
                if (!allowRemote && ops.IsRemote(directory)) return null;
                var absolute=ops.FullPath(directory);
                if (string.IsNullOrWhiteSpace(absolute) || absolute.IndexOf('\0')>=0 ||
                    !Path.IsPathFullyQualified(absolute)) return null;
                if (!allowRemote && !string.Equals(directory,absolute,StringComparison.OrdinalIgnoreCase) && ops.IsRemote(absolute))
                    return null;
                var root=Path.EndsInDirectorySeparator(absolute) ? absolute : absolute+Path.DirectorySeparatorChar;
                path=ops.FullPath(Path.Combine(root,path));
                if (!path.StartsWith(root,StringComparison.OrdinalIgnoreCase) || path.IndexOf('\0')>=0) return null;
            }
            var ext=Path.GetExtension(path).ToLowerInvariant();
            return (ext==".png" || ext==".ico" || ext==".exe") &&
                (allowRemote || !ops.IsRemote(path)) && ops.Exists(path) ? path : null;
        }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (System.Security.SecurityException) { return null; }
    }

    public static string? ResolveCustom(string? configured) =>
        ResolveCustomCore(configured,p=>FindCustomPath(p,allowRemote:false),path=>
        {
            var file=new FileInfo(path);
            return (file.Length,file.LastWriteTimeUtc.Ticks);
        },Validation,p=>LoadImage(p)!=null);

    internal static string? ResolveCustomCore(string? configured,Func<string?,string?> find,
        Func<string,(long Length,long WriteTicks)> metadata,IconValidationCache cache,Func<string,bool> load)
    {
        try
        {
            var path=find(configured);
            if (string.IsNullOrWhiteSpace(path) || path.IndexOf('\0')>=0 ||
                !Path.IsPathFullyQualified(path)) return null;
            var (length,ticks)=metadata(path);
            if (length<=0 || ticks<0 || ticks>DateTime.MaxValue.Ticks) return null;
            return cache.IsValid(path,length,ticks,load) ? path : null;
        }
        catch (Exception ex) when (IsIconImportFailure(ex)) { return null; }
    }

    public static string StoreIcon(string path)
    {
        // A corrupt host profile location must not create Icons in the
        // working directory or a drive-relative location. Capture it once.
        var storage=_storageDirectory;
        if (storage!=null && (string.IsNullOrWhiteSpace(storage) || storage.IndexOf('\0')>=0 ||
            !Path.IsPathFullyQualified(storage)))
            throw new InvalidDataException("The Runner icon storage directory is not an absolute path.");
        var source=FindCustomPathCore(path,true,true,storage ?? PluginDirectory,NativePaths)
            ?? throw new InvalidDataException("Choose a valid PNG, ICO or EXE file.");
        var bitmap=LoadImage(source,StoredIconSize)
            ?? throw new InvalidDataException("The selected file has no valid, supported icon.");
        if (storage==null) return ExecutablePathResolver.FormatSelectedPath(source);
        var icons=Path.Combine(storage,"Icons");
        Directory.CreateDirectory(icons);
        // Store a normalized, bounded PNG, not a second read of potentially changed
        // source bytes. This also strips unnecessary ICO frames and image metadata.
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var buffer=new MemoryStream();
        encoder.Save(buffer);
        byte[] data=buffer.ToArray();
        const string ext=".png";
        var name = Convert.ToHexString(SHA256.HashData(data)) + ext;
        var destination = Path.Combine(icons,name);
        if (File.Exists(destination) && new FileInfo(destination).Length==data.Length)
        {
            using var existing=File.OpenRead(destination);
            if (CryptographicOperations.FixedTimeEquals(SHA256.HashData(existing),SHA256.HashData(data)))
            {
                // A failed decode (e.g. a transient sharing violation or an
                // externally repaired file with unchanged metadata) may have
                // cached a negative result. We have just verified these bytes.
                Validation.Invalidate(destination);QueryIcons.Invalidate();
                return Path.Combine("Icons",name);
            }
        }
        // Repair a corrupt cached asset without ever exposing a partially written image.
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp,data);
            File.Move(temp,destination,true);
            Validation.Invalidate(destination);QueryIcons.Invalidate();
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return Path.Combine("Icons",name);
    }

    // A portable configuration refers to assets beside the imported JSON,
    // not to assets in the currently running profile.
    internal static string? ImportedRelativeIconPath(string settingsPath,string configured) =>
        ImportedRelativeIconPathCore(settingsPath,configured,Path.GetFullPath,Path.GetFullPath);

    internal static string? ImportedRelativeIconPathCore(string settingsPath,string configured,
        Func<string,string> fullPath,Func<string,string,string> relativePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(settingsPath) || settingsPath.IndexOf('\0')>=0) return null;
            var relative=ExecutablePathResolver.NormalizeDirectory(configured);
            if (string.IsNullOrWhiteSpace(relative) || relative.IndexOf('\0')>=0 || Path.IsPathRooted(relative) ||
                ExecutablePathResolver.IsUrl(relative)) return null;
            var directory=Path.GetDirectoryName(fullPath(settingsPath));
            if (string.IsNullOrWhiteSpace(directory) || directory.IndexOf('\0')>=0 ||
                !Path.IsPathFullyQualified(directory)) return null;
            var root=Path.EndsInDirectorySeparator(directory) ? directory : directory+Path.DirectorySeparatorChar;
            var full=relativePath(relative,directory);
            if (!full.StartsWith(root,StringComparison.OrdinalIgnoreCase) || full.IndexOf('\0')>=0) return null;
            return full;
        }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (System.Security.SecurityException) { return null; }
    }

    internal static bool ImportRelativeIcon(Command command,string settingsPath)
    {
        if (command.IconMode!=CommandIconMode.Custom) return true;
        if (string.IsNullOrWhiteSpace(command.CustomIconPath)) return false;
        var normalized=ExecutablePathResolver.NormalizeDirectory(command.CustomIconPath);
        // Keep absolute references unchanged, but report missing, remote and
        // unsupported images consistently with the search-result fallback.
        if (Path.IsPathFullyQualified(normalized)) return ResolveCustom(command.CustomIconPath)!=null;
        var source=ImportedRelativeIconPath(settingsPath,command.CustomIconPath);
        if (source==null)
        {
            // An unresolved relative reference must not bind to a different
            // asset in the destination profile.
            command.CustomIconPath="";
            return false;
        }
        return ImportResolvedIcon(command,source);
    }

    internal static bool ImportResolvedIcon(Command command,string source)
    {
        // Copy a local icon first: a valid source in an exotic Windows
        // namespace need not be representable as a persistent file URI.
        // Never probe or copy network-backed assets during automatic import.
        try
        {
            if (source.IndexOf('\0')<0 && Path.IsPathFullyQualified(source) && !ExecutablePathResolver.IsRemotePath(source))
            {
                command.CustomIconPath=StoreIcon(source);
                return true;
            }
        }
        catch (Exception ex) when (IsIconImportFailure(ex)) { }

        // If copying failed, keep a lossless absolute reference when possible.
        // Otherwise mark the icon unavailable instead of aborting the entire
        // settings import or accidentally binding to a destination-relative icon.
        try { command.CustomIconPath=ExecutablePathResolver.FormatSelectedPath(source); }
        catch (Exception ex) when (IsIconImportFailure(ex)) { command.CustomIconPath=""; }
        return false;
    }

    private static bool IsIconImportFailure(Exception ex) =>
        ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or FormatException or System.Security.SecurityException;

    public static ImageSource? Preview(Command command) =>
        PreviewCore(Resolve(command),PluginDirectory,path=>LoadImage(path));

    internal static ImageSource? PreviewCore(string path,string pluginDirectory,Func<string,ImageSource?> load)
    {
        string fallback=Path.Combine(pluginDirectory,DefaultIcon);
        if (path.StartsWith(AppExecutionAliasIcon.DataPrefix,StringComparison.Ordinal))
            return AppExecutionAliasIcon.DecodeLogo(path) ?? load(fallback);
        if (!Path.IsPathFullyQualified(path)) path=Path.Combine(pluginDirectory,path);
        var image=load(path);
        // Missing or damaged default assets need only one decode attempt.
        return image ?? (string.Equals(path,fallback,StringComparison.OrdinalIgnoreCase) ? null : load(fallback));
    }

    internal static bool ValidSize(int width,int height) =>
        width>0 && height>0 && width<=4096 && height<=4096 &&
        (long)width*height<=MaximumIconPixels;

    // WIC can expose many frames and large dimensions without decoding pixels.
    // Validate all frame metadata before choosing or materializing an image.
    internal static int SelectBestFrame<T>(IReadOnlyList<T> frames,Func<T,(int Width,int Height)> size)
    {
        if (frames.Count==0 || frames.Count>64) return -1;
        int best=-1;
        long bestArea=0;
        for(int i=0;i<frames.Count;i++)
        {
            var (width,height)=size(frames[i]);
            if (!ValidSize(width,height)) return -1;
            long area=(long)width*height;
            if (area>bestArea) { best=i;bestArea=area; }
        }
        return best;
    }

    private static BitmapSource? LoadImage(string path,int maximumSize=StoredIconSize) =>
        LoadImageCore(path,maximumSize,System.Drawing.Icon.ExtractAssociatedIcon);

    // Keep extraction and handle conversion as native boundaries, while
    // testing the actual null-icon and bounded pixel materialization logic.
    internal static BitmapSource? LoadImageCore(string path,int maximumSize,
        Func<string,System.Drawing.Icon?> extractAssociatedIcon,
        Func<IntPtr,BitmapSource>? convertIcon=null)
    {
        try
        {
            if (maximumSize<=0 || maximumSize>4096 || !File.Exists(path)) return null;
            BitmapSource Detach(BitmapSource frame)
            {
                if (!ValidSize(frame.PixelWidth,frame.PixelHeight)) throw new InvalidDataException("Icon dimensions exceed the limit.");
                double scale=Math.Min(1d,(double)maximumSize/Math.Max(frame.PixelWidth,frame.PixelHeight));
                BitmapSource scaled=scale<1d ? new TransformedBitmap(frame,new ScaleTransform(scale,scale)) : frame;
                var converted=scaled.Format==PixelFormats.Bgra32 ? scaled :
                    new FormatConvertedBitmap(scaled,PixelFormats.Bgra32,null,0);
                int stride=checked(converted.PixelWidth*4);
                var pixels=new byte[checked(stride*converted.PixelHeight)];
                converted.CopyPixels(pixels,stride,0);
                var result=BitmapSource.Create(converted.PixelWidth,converted.PixelHeight,96,96,PixelFormats.Bgra32,null,pixels,stride);
                result.Freeze();
                return result;
            }

            if (Path.GetExtension(path).Equals(".exe",StringComparison.OrdinalIgnoreCase))
            {
                using var icon=extractAssociatedIcon(path);
                if (icon==null) return null;
                // Keep HICON alive through the detached, frozen pixel copy.
                var frame=convertIcon==null
                    ? Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions())
                    : convertIcon(icon.Handle);
                return Detach(frame);
            }

            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if (stream.Length>MaxImageBytes) return null;
            // Inspect decoder frame metadata before materializing pixels.
            var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnDemand);
            if (decoder is not PngBitmapDecoder && decoder is not IconBitmapDecoder) return null;
            int best=SelectBestFrame(decoder.Frames,frame=>(frame.PixelWidth,frame.PixelHeight));
            return best<0 ? null : Detach(decoder.Frames[best]);
        }
        catch (Exception) { return null; }
    }
}
