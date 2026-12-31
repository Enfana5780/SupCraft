using SupCraft.Core;

namespace SupCraft.Server;

public sealed class ConversionRunner
{
    readonly AppPaths paths;
    readonly WorkspaceService workspace;

    public ConversionRunner(AppPaths paths, WorkspaceService workspace)
    {
        this.paths = paths;
        this.workspace = workspace;
    }

    public async Task<IReadOnlyList<string>> RunAsync(JobRecord job, Action<string> log, Action<int> progress, CancellationToken cancellationToken)
    {
        await workspace.RevalidateAsync(job, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var progressGate = new object();
        int lastProgress = 0;
        void Report(int value)
        {
            int next = Math.Clamp(value, 0, 100);
            lock (progressGate)
            {
                if (next <= lastProgress) return;
                lastProgress = next;
                try { progress(next); }
                catch (Exception) { }
            }
        }
        void SafeLogLine(string line)
        {
            try { log(line); }
            catch (Exception) { }
        }
        Action<string> safeLog = line =>
        {
            line ??= "";
            try
            {
                if (line.StartsWith("开始：", StringComparison.Ordinal)) Report(25);
                else if (line.StartsWith("逐帧加速：", StringComparison.Ordinal)) Report(65);
                else if (line.StartsWith("PGS ", StringComparison.Ordinal) && line[4..].Split('/') is [var current, var count]
                    && int.TryParse(current, out int done) && int.TryParse(count, out int total)
                    && done >= 0 && done <= total && total > 0)
                    Report(65 + (int)(20L * done / total));
                else if (line.StartsWith("SUPer：", StringComparison.Ordinal)) Report(65);
                else if (line.StartsWith("完成：", StringComparison.Ordinal)) Report(88);
            }
            catch (Exception) { }
            SafeLogLine(line);
        };

        if (!File.Exists(job.SourcePath) || !job.SourcePath.EndsWith(".ass", StringComparison.OrdinalIgnoreCase))
            throw new ApiException("source_invalid", "源 ASS 文件不存在或格式不受支持。");
        if (!File.Exists(paths.ToolchainPath))
            throw new ApiException("toolchain_missing", "转换组件未安装：" + paths.ToolchainPath);
        var jobOptions = job.Options ?? new JobOptions();
        ValidateOptions(jobOptions);
        Report(5);
        cancellationToken.ThrowIfCancellationRequested();

        OutputPublisher.JobTempDirectory? temp = null;
        try
        {
            string output = job.OutputDirectory;
            temp = OutputPublisher.CreateTemp(output);
            string inputDirectory = Path.Combine(temp.Path, "input");
            string stageDirectory = Path.Combine(temp.Path, "stage");
            string workRoot = Path.Combine(temp.Path, "work");
            Directory.CreateDirectory(inputDirectory);
            Directory.CreateDirectory(stageDirectory);
            Directory.CreateDirectory(workRoot);

            string desiredBase = OutputPublisher.SafeBaseName(job.SourcePath);
            // Keep the conversion copy and intermediate outputs on a fixed ASCII name so the
            // final literal filename never leaks into internal tool arguments or paths.
            string input = Path.Combine(inputDirectory, "input.ass");
            safeLog($"源文件：{Path.GetFileName(job.SourcePath)}");
            var replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (job.FontReplacements != null)
            {
                foreach (var pair in job.FontReplacements)
                    replacements[AssFontDocument.Key(pair.Key)] = pair.Value;
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (replacements.Count > 0)
            {
                var document = AssFontDocument.Read(job.SourcePath);
                byte[] replaced = document.Replace(replacements, out int changes);
                if (changes > 0)
                {
                    await File.WriteAllBytesAsync(input, replaced, cancellationToken);
                    safeLog($"字体替换：{changes} 处；仅作用于本次转换副本。");
                }
                else
                {
                    File.Copy(job.SourcePath, input, overwrite: false);
                }
            }
            else
            {
                File.Copy(job.SourcePath, input, overwrite: false);
            }
            Report(10);
            cancellationToken.ThrowIfCancellationRequested();

            string[] extraFonts = jobOptions.UseBuiltinFallback && workspace.HasBuiltinFonts() ? [paths.BuiltinFontDirectory] : [];
            var rendererEnvironment = new Dictionary<string, string>(StringComparer.Ordinal);
            string? builtinFontConfig = Environment.GetEnvironmentVariable("SUPCRAFT_FONTCONFIG_BUILTIN");
            if (jobOptions.UseBuiltinFallback && !string.IsNullOrWhiteSpace(builtinFontConfig) && File.Exists(builtinFontConfig))
                rendererEnvironment["FONTCONFIG_FILE"] = builtinFontConfig;
            var options = new ConversionOptions(
                stageDirectory,
                job.FontDirectory,
                jobOptions.Height,
                jobOptions.FrameRate,
                jobOptions.OutputFormat,
                jobOptions.Language,
                jobOptions.Hdr,
                jobOptions.DimPercent,
                jobOptions.PalettePng,
                jobOptions.UseGpu,
                TempDirectory: workRoot,
                KeepWorkOnFailure: false,
                ExtraFontDirectories: extraFonts,
                RendererEnvironment: rendererEnvironment.Count > 0 ? rendererEnvironment : null,
                FastEffects: jobOptions.FastEffects);
            var tools = Toolchain.Load(paths.ToolchainPath);
            var service = new ConversionService(tools);
            Report(15);
            var outputs = await service.ConvertAsync(input, options, new HashSet<string>(StringComparer.OrdinalIgnoreCase), safeLog, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Report(90);

            bool wantSup = jobOptions.OutputFormat != OutputFormat.Bdn;
            bool wantBdn = jobOptions.OutputFormat != OutputFormat.Sup;
            string stageRoot = Path.GetFullPath(stageDirectory);
            string stagePrefix = Path.EndsInDirectorySeparator(stageRoot) ? stageRoot : stageRoot + Path.DirectorySeparatorChar;
            string? stagedSup = null;
            string? stagedXml = null;
            foreach (string staged in outputs)
            {
                string full = Path.GetFullPath(staged);
                if (!full.StartsWith(stagePrefix, AppPaths.PathComparison))
                    throw new ConversionException("发布", "转换输出超出任务临时目录。", full);
                if (full.EndsWith(".sup", StringComparison.OrdinalIgnoreCase)) stagedSup = full;
                else if (full.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) stagedXml = full;
            }
            if (wantSup && stagedSup == null) throw new ConversionException("SUP 验证", "未生成 SUP。");
            if (wantBdn && stagedXml == null) throw new ConversionException("BDN 验证", "未生成 BDN XML。");
            double expectedEnd = wantSup ? AssDocument.Read(input).LastEnd : 0;
            Report(94);
            var published = OutputPublisher.Publish(stageRoot, stagedSup, stagedXml, output, desiredBase, expectedEnd, safeLog, cancellationToken);
            Report(100);
            return published;
        }
        finally
        {
            temp?.Delete(SafeLogLine);
        }
    }

    public static void ValidateOptions(JobOptions options)
    {
        if (options.Height is not (720 or 1080 or 1440 or 2160)) throw new ApiException("option_invalid", "分辨率无效。", "height");
        if (!new[] { 23.976, 24, 25, 29.97, 50, 59.94 }.Contains(options.FrameRate)) throw new ApiException("option_invalid", "帧率无效。", "frameRate");
        if (options.DimPercent is < 0 or > 100) throw new ApiException("option_invalid", "亮度缩减必须在 0-100 之间。", "dimPercent");
        if ((options.Format ?? "").ToLowerInvariant() is not ("sup" or "bdn" or "both")) throw new ApiException("option_invalid", "输出格式无效。", "format");
        if (options.Height > 1080 && options.OutputFormat != OutputFormat.Bdn) throw new ApiException("option_invalid", "1440p / 2160p 仅支持 BDN。", "height");
        if (string.IsNullOrWhiteSpace(options.Language) || !System.Text.RegularExpressions.Regex.IsMatch(options.Language, "^[A-Za-z]{3}$"))
            throw new ApiException("option_invalid", "语言代码必须是 3 位字母，例如 zho。", "language");
    }
}
