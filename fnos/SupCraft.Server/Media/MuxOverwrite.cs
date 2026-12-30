using System.Runtime.InteropServices;

namespace SupCraft.Server;

public static class MuxSourceSnapshot
{
    public static (long Length, long ModifiedUtcTicks) Capture(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ApiException("path_required", "源视频路径不能为空。", "sourcePath");
        if (OutputPublisher.IsSymbolicLink(path))
            throw new ApiException("path_symlink", "源视频不能是符号链接：" + path, "sourcePath");
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new ApiException("path_missing", "源视频不存在或无效：" + path, "sourcePath");
            return (info.Length, info.LastWriteTimeUtc.Ticks);
        }
        catch (ApiException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new ApiException("source_unreadable", "无法读取源视频状态：" + path, "sourcePath");
        }
    }

    public static void RequireUnchanged(JobRecord job, string path)
    {
        if (job.SourceLength is null || job.SourceModifiedUtcTicks is null)
            throw new ApiException("source_changed", "任务缺少源视频状态快照，请重新扫描并提交。", "sourcePath");
        var current = Capture(path);
        if (current.Length != job.SourceLength.Value || current.ModifiedUtcTicks != job.SourceModifiedUtcTicks.Value)
            throw new ApiException("source_changed", "源视频自提交后已发生变化，请重新扫描并提交。", "sourcePath");
    }
}

public static class MuxAtomicReplace
{
    const uint PermissionMask = 0x1FF;

    [DllImport("libc", SetLastError = true, EntryPoint = "rename")]
    static extern int Rename(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string oldPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string newPath);

    [DllImport("libc", SetLastError = true, EntryPoint = "chmod")]
    static extern int Chmod(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        uint mode);

    public static string Replace(string tempOutput, string sourcePath, string sourceDirectory, JobRecord job, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
            throw new ApiException("overwrite_unsupported", "当前平台不支持原子覆盖原文件。");
        if (OutputPublisher.IsSymbolicLink(tempOutput) || !File.Exists(tempOutput))
            throw new ApiException("mux_failed", "未生成封装输出文件。");
        if (OutputPublisher.IsSymbolicLink(sourcePath))
            throw new ApiException("path_symlink", "源视频不能是符号链接：" + sourcePath);
        if (!File.Exists(sourcePath))
            throw new ApiException("path_missing", "源视频不存在：" + sourcePath);

        string expectedDirectory;
        string? actualDirectory;
        string tempFull;
        try
        {
            expectedDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceDirectory));
            actualDirectory = Path.GetDirectoryName(Path.GetFullPath(sourcePath));
            tempFull = Path.GetFullPath(tempOutput);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ApiException("overwrite_invalid", "覆盖路径无效。");
        }
        if (string.IsNullOrEmpty(actualDirectory))
            throw new ApiException("overwrite_invalid", "源视频所在目录无效。");
        actualDirectory = Path.TrimEndingDirectorySeparator(actualDirectory);
        if (!string.Equals(actualDirectory, expectedDirectory, AppPaths.PathComparison))
            throw new ApiException("overwrite_invalid", "覆盖目标不在源视频所在目录。");
        if (OutputPublisher.IsSymbolicLink(actualDirectory) || !Directory.Exists(actualDirectory))
            throw new ApiException("path_symlink", "源视频所在目录无效或为符号链接：" + actualDirectory);
        string tempDirectory = Path.GetDirectoryName(tempFull) ?? "";
        if (!tempDirectory.StartsWith(actualDirectory + Path.DirectorySeparatorChar, AppPaths.PathComparison))
            throw new ApiException("overwrite_invalid", "临时封装文件不在源视频所在目录，无法同文件系统原子替换。");

        cancellationToken.ThrowIfCancellationRequested();
        UnixFileMode originalMode;
        try
        {
            originalMode = File.GetUnixFileMode(sourcePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new ApiException("overwrite_failed", "无法读取源视频权限位：" + ex.Message);
        }
        uint normalMode = (uint)originalMode & PermissionMask;
        if (Chmod(tempFull, normalMode) != 0)
        {
            int errno = Marshal.GetLastWin32Error();
            throw new ApiException("overwrite_failed", $"无法设置临时封装文件权限（errno {errno}），原文件未改动。");
        }
        MuxSourceSnapshot.RequireUnchanged(job, sourcePath);
        cancellationToken.ThrowIfCancellationRequested();
        if (Rename(tempFull, sourcePath) != 0)
        {
            int errno = Marshal.GetLastWin32Error();
            throw new ApiException("overwrite_failed", $"无法原子替换源视频（errno {errno}），原文件未改动。");
        }
        return sourcePath;
    }
}
