param(
    [string]$Version = "0.2.0",
    [string]$Configuration = "Release",
    [string]$Platform = "x64",
    [string]$DistRoot = "",
    [string]$EverythingSourceDir = "",
    [switch]$SkipDistBuild,
    [switch]$SkipEverythingRuntime
)

$ErrorActionPreference = "Stop"

function Resolve-CscPath {
    $candidates = @(
        (Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"),
        (Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe")
    )

    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            return $candidate
        }
    }

    throw "csc.exe (.NET Framework 4.x) was not found under $env:WINDIR\Microsoft.NET."
}

function Normalize-AssemblyVersion {
    param([string]$InputVersion)

    $clean = $InputVersion.Trim().TrimStart("v", "V")
    $parts = $clean.Split(".")
    $nums = @()
    foreach ($p in $parts) {
        $n = 0
        if ([int]::TryParse($p, [ref]$n) -and $n -ge 0) {
            $nums += $n
        } else {
            $nums += 0
        }
    }
    while ($nums.Count -lt 4) {
        $nums += 0
    }
    return ($nums[0..3] -join ".")
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if ([string]::IsNullOrWhiteSpace($DistRoot)) {
    $DistRoot = Join-Path $repoRoot "dist"
} elseif (-not [System.IO.Path]::IsPathRooted($DistRoot)) {
    $DistRoot = Join-Path $repoRoot $DistRoot
}

$cleanVersion = $Version.Trim().TrimStart("v", "V")
$assemblyVersion = Normalize-AssemblyVersion -InputVersion $cleanVersion

if (-not $SkipDistBuild) {
    Write-Host "=== Step 1: Building verified portable distribution via package-dist.ps1 ==="
    $distArgs = @{
        Configuration = $Configuration
        Platform      = $Platform
        DistRoot      = $DistRoot
    }
    if (-not [string]::IsNullOrWhiteSpace($EverythingSourceDir)) {
        $distArgs["EverythingSourceDir"] = $EverythingSourceDir
    }
    if ($SkipEverythingRuntime) {
        $distArgs["SkipEverythingRuntime"] = $true
    }

    & (Join-Path $PSScriptRoot "package-dist.ps1") @distArgs
    if ($LASTEXITCODE -ne 0) {
        throw "package-dist.ps1 failed with exit code $LASTEXITCODE."
    }
}

$sourceZip = Join-Path $DistRoot "WinFinder-portable.zip"
if (-not (Test-Path -LiteralPath $sourceZip -PathType Leaf)) {
    throw "Expected portable archive was not found: $sourceZip"
}

$iconPath = Join-Path $repoRoot "app-icon.ico"
if (-not (Test-Path -LiteralPath $iconPath -PathType Leaf)) {
    throw "Application icon was not found: $iconPath"
}

$cscPath = Resolve-CscPath
$stagingDir = Join-Path $DistRoot "_sfx_build"
if (Test-Path -LiteralPath $stagingDir) {
    Remove-Item -LiteralPath $stagingDir -Recurse -Force
}
New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null

$stubSourcePath = Join-Path $stagingDir "PortableStub.cs"
$stubManifestPath = Join-Path $stagingDir "PortableStub.manifest"
$stubExePath = Join-Path $stagingDir "WinFinderPortableStub.exe"

$manifestXml = @'
<?xml version="1.0" encoding="utf-8"?>
<assembly manifestVersion="1.0" xmlns="urn:schemas-microsoft-com:asm.v1">
  <assemblyIdentity version="1.0.0.0" name="WinFinder.Portable.Launcher"/>
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v2">
    <security>
      <requestedPrivileges xmlns="urn:schemas-microsoft-com:asm.v3">
        <requestedExecutionLevel level="asInvoker" uiAccess="false"/>
      </requestedPrivileges>
    </security>
  </trustInfo>
  <compatibility xmlns="urn:schemas-microsoft-com:compatibility.v1">
    <application>
      <supportedOS Id="{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}"/>
      <supportedOS Id="{1f676c76-80e1-4239-95bb-83d0f6d0da78}"/>
    </application>
  </compatibility>
  <application xmlns="urn:schemas-microsoft-com:asm.v3">
    <windowsSettings>
      <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/PM</dpiAware>
      <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2, PerMonitor</dpiAwareness>
    </windowsSettings>
  </application>
</assembly>
'@
Set-Content -LiteralPath $stubManifestPath -Value $manifestXml -Encoding UTF8

$stubCodeTemplate = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("WinFinder Portable")]
[assembly: AssemblyDescription("WinFinder Single-File Portable Edition")]
[assembly: AssemblyCompany("WinFinder")]
[assembly: AssemblyProduct("WinFinder")]
[assembly: AssemblyCopyright("Copyright (c) 2024-2026 WinFinder")]
[assembly: AssemblyVersion("__ASM_VERSION__")]
[assembly: AssemblyFileVersion("__ASM_VERSION__")]
[assembly: AssemblyInformationalVersion("__INFO_VERSION__")]

namespace WinFinder.PortableLauncher
{
    internal static class Program
    {
        private const string Magic = "WINFINDER_SFX_V1";
        private const int FooterSize = 48; // 8 (offset) + 8 (length) + 16 (sha256 prefix) + 16 (magic)
        private const string AppVersionLabel = "__INFO_VERSION__";

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                string selfExe = Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(selfExe) || !File.Exists(selfExe))
                {
                    selfExe = Process.GetCurrentProcess().MainModule.FileName;
                }

                string selfDir = Path.GetDirectoryName(selfExe);
                bool portableLocal = File.Exists(Path.Combine(selfDir, ".portable")) ||
                                     File.Exists(Path.Combine(selfDir, "portable.marker"));
                bool forceReset = false;
                List<string> forwardedArgs = new List<string>();

                if (args != null)
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        string arg = args[i];
                        if (string.Equals(arg, "--portable-local", StringComparison.OrdinalIgnoreCase))
                        {
                            portableLocal = true;
                        }
                        else if (string.Equals(arg, "--reset-portable-cache", StringComparison.OrdinalIgnoreCase))
                        {
                            forceReset = true;
                        }
                        else
                        {
                            forwardedArgs.Add(arg);
                        }
                    }
                }

                PayloadInfo payload = ReadPayloadFooter(selfExe);
                string hashHex = BytesToHex(payload.Sha256Prefix);
                string folderName = "v" + AppVersionLabel + "-" + hashHex.Substring(0, 12);

                string runtimeRoot = portableLocal
                    ? Path.Combine(selfDir, "WinFinder_Runtime")
                    : Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "WinFinder",
                        "PortableRuntime");

                string targetDir = Path.Combine(runtimeRoot, folderName);

                // Fast path: already extracted and ready -> zero UI overhead, instant launch.
                if (!forceReset && IsRuntimeReady(targetDir))
                {
                    LaunchWinFinder(targetDir, selfExe, selfDir, forwardedArgs);
                    return 0;
                }

                Directory.CreateDirectory(runtimeRoot);

                using (Mutex mutex = new Mutex(false, "Local\\WinFinder_PortableExtract_" + hashHex))
                {
                    bool acquired = false;
                    try
                    {
                        try
                        {
                            acquired = mutex.WaitOne(TimeSpan.FromMinutes(5), false);
                        }
                        catch (AbandonedMutexException)
                        {
                            acquired = true;
                        }

                        if (!acquired)
                        {
                            ShowError("等待其他 WinFinder 便携版实例完成初始化超时，请稍后重试。");
                            return 1;
                        }

                        if (!forceReset && IsRuntimeReady(targetDir))
                        {
                            LaunchWinFinder(targetDir, selfExe, selfDir, forwardedArgs);
                            return 0;
                        }

                        Exception extractionError = ExtractWithSplash(selfExe, payload, runtimeRoot, targetDir, forceReset);
                        if (extractionError != null)
                        {
                            ShowError("无法初始化 WinFinder 便携版：\r\n" + extractionError.Message);
                            return 1;
                        }
                    }
                    finally
                    {
                        if (acquired)
                        {
                            try { mutex.ReleaseMutex(); } catch { }
                        }
                    }
                }

                LaunchWinFinder(targetDir, selfExe, selfDir, forwardedArgs);
                return 0;
            }
            catch (Exception ex)
            {
                ShowError("启动 WinFinder 便携版失败：\r\n" + ex.Message);
                return 1;
            }
        }

        private static bool IsRuntimeReady(string targetDir)
        {
            return Directory.Exists(targetDir) &&
                   File.Exists(Path.Combine(targetDir, ".ready")) &&
                   File.Exists(Path.Combine(targetDir, "WinFinder.exe"));
        }

        private static PayloadInfo ReadPayloadFooter(string exePath)
        {
            using (FileStream fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (fs.Length < FooterSize)
                {
                    throw new InvalidDataException("可执行文件结构不完整（缺少便携包尾部标记）。");
                }

                fs.Seek(-FooterSize, SeekOrigin.End);
                byte[] footer = new byte[FooterSize];
                ReadExact(fs, footer, 0, FooterSize);

                string magic = Encoding.ASCII.GetString(footer, 32, 16);
                if (!string.Equals(magic, Magic, StringComparison.Ordinal))
                {
                    throw new InvalidDataException("未检测到有效的 WinFinder 便携版数据包。");
                }

                long offset = BitConverter.ToInt64(footer, 0);
                long length = BitConverter.ToInt64(footer, 8);
                if (offset <= 0 || length <= 0 || offset + length != fs.Length - FooterSize)
                {
                    throw new InvalidDataException("便携版数据包偏移或长度校验异常，文件可能已损坏。");
                }

                byte[] hashPrefix = new byte[16];
                Buffer.BlockCopy(footer, 16, hashPrefix, 0, 16);

                return new PayloadInfo(offset, length, hashPrefix);
            }
        }

        private static Exception ExtractWithSplash(
            string selfExe,
            PayloadInfo payload,
            string runtimeRoot,
            string targetDir,
            bool forceReset)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Exception workerError = null;
            using (SplashForm splash = new SplashForm(selfExe, AppVersionLabel))
            {
                splash.Shown += delegate
                {
                    Thread worker = new Thread(delegate()
                    {
                        try
                        {
                            PerformExtraction(selfExe, payload, runtimeRoot, targetDir, forceReset, delegate(int percent, string status)
                            {
                                splash.UpdateProgress(percent, status);
                            });
                        }
                        catch (Exception ex)
                        {
                            workerError = ex;
                        }
                        finally
                        {
                            splash.FinishAndClose();
                        }
                    });
                    worker.IsBackground = true;
                    worker.Start();
                };

                Application.Run(splash);
            }

            return workerError;
        }

        private static void PerformExtraction(
            string selfExe,
            PayloadInfo payload,
            string runtimeRoot,
            string targetDir,
            bool forceReset,
            Action<int, string> reportProgress)
        {
            reportProgress(2, "正在校验便携包完整性...");

            using (FileStream fs = new FileStream(selfExe, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                VerifyPayloadHash(fs, payload, reportProgress);

                string stagingDir = targetDir + ".staging_" + Process.GetCurrentProcess().Id + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                Directory.CreateDirectory(stagingDir);

                try
                {
                    string stagingFullPrefix = Path.GetFullPath(stagingDir);
                    if (!stagingFullPrefix.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
                    {
                        stagingFullPrefix += Path.DirectorySeparatorChar;
                    }

                    reportProgress(14, "正在解压运行环境与解码组件...");

                    using (SubReadStream payloadStream = new SubReadStream(fs, payload.Offset, payload.Length))
                    using (ZipArchive archive = new ZipArchive(payloadStream, ZipArchiveMode.Read, true))
                    {
                        long totalBytes = 0;
                        int entryCount = archive.Entries.Count;
                        for (int i = 0; i < entryCount; i++)
                        {
                            long entryLen = archive.Entries[i].Length;
                            if (entryLen > 0)
                            {
                                totalBytes += entryLen;
                            }
                        }

                        long extractedBytes = 0;
                        byte[] buffer = new byte[131072];
                        int lastPercent = 14;

                        for (int i = 0; i < entryCount; i++)
                        {
                            ZipArchiveEntry entry = archive.Entries[i];
                            string relPath = NormalizeEntryPath(entry.FullName);
                            if (string.IsNullOrEmpty(relPath))
                            {
                                continue;
                            }

                            bool isDirectory = string.IsNullOrEmpty(entry.Name) ||
                                               entry.FullName.EndsWith("/", StringComparison.Ordinal) ||
                                               entry.FullName.EndsWith("\\", StringComparison.Ordinal);

                            string destPath = Path.GetFullPath(Path.Combine(stagingDir, relPath));
                            if (!destPath.StartsWith(stagingFullPrefix, StringComparison.OrdinalIgnoreCase))
                            {
                                throw new InvalidDataException("检测到非法压缩包路径：" + entry.FullName);
                            }

                            if (isDirectory)
                            {
                                Directory.CreateDirectory(destPath);
                                continue;
                            }

                            string parentDir = Path.GetDirectoryName(destPath);
                            if (!string.IsNullOrEmpty(parentDir))
                            {
                                Directory.CreateDirectory(parentDir);
                            }

                            using (Stream entryStream = entry.Open())
                            using (FileStream outStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                int bytesRead;
                                while ((bytesRead = entryStream.Read(buffer, 0, buffer.Length)) > 0)
                                {
                                    outStream.Write(buffer, 0, bytesRead);
                                    extractedBytes += bytesRead;

                                    if (totalBytes > 0)
                                    {
                                        int pct = 14 + (int)((extractedBytes * 82L) / totalBytes);
                                        if (pct > lastPercent)
                                        {
                                            lastPercent = pct;
                                            reportProgress(Math.Min(pct, 96), "正在解压运行环境与解码组件...");
                                        }
                                    }
                                }
                            }

                            try
                            {
                                DateTime utc = entry.LastWriteTime.UtcDateTime;
                                if (utc.Year >= 1980 && utc.Year <= 2100)
                                {
                                    File.SetLastWriteTimeUtc(destPath, utc);
                                }
                            }
                            catch
                            {
                            }
                        }
                    }

                    string stagedExe = Path.Combine(stagingDir, "WinFinder.exe");
                    if (!File.Exists(stagedExe))
                    {
                        throw new FileNotFoundException("解压后未找到 WinFinder.exe 主程序。");
                    }

                    reportProgress(98, "正在完成初始化...");

                    string readyContent = string.Format(
                        "version={0}\r\nhash={1}\r\nextractedUtc={2:O}\r\n",
                        AppVersionLabel,
                        BytesToHex(payload.Sha256Prefix),
                        DateTime.UtcNow);
                    File.WriteAllText(Path.Combine(stagingDir, ".ready"), readyContent, Encoding.UTF8);

                    if (Directory.Exists(targetDir))
                    {
                        try
                        {
                            Directory.Delete(targetDir, true);
                        }
                        catch
                        {
                            if (!forceReset && IsRuntimeReady(targetDir))
                            {
                                TryDeleteDirectory(stagingDir);
                                return;
                            }
                            throw;
                        }
                    }

                    Directory.Move(stagingDir, targetDir);
                    CleanupOldRuntimes(runtimeRoot, targetDir);
                    reportProgress(100, "准备就绪，正在启动 WinFinder...");
                }
                catch
                {
                    TryDeleteDirectory(stagingDir);
                    throw;
                }
            }
        }

        private static void VerifyPayloadHash(FileStream fs, PayloadInfo payload, Action<int, string> reportProgress)
        {
            fs.Seek(payload.Offset, SeekOrigin.Begin);
            using (SHA256 sha = SHA256.Create())
            {
                byte[] buffer = new byte[262144];
                long remaining = payload.Length;
                long processed = 0;
                int lastPercent = 2;

                while (remaining > 0)
                {
                    int toRead = (int)Math.Min(buffer.Length, remaining);
                    int read = fs.Read(buffer, 0, toRead);
                    if (read <= 0)
                    {
                        throw new EndOfStreamException("读取便携包数据时意外到达文件末尾。");
                    }

                    sha.TransformBlock(buffer, 0, read, null, 0);
                    remaining -= read;
                    processed += read;

                    int pct = 2 + (int)((processed * 12L) / payload.Length);
                    if (pct > lastPercent)
                    {
                        lastPercent = pct;
                        reportProgress(Math.Min(pct, 14), "正在校验便携包完整性...");
                    }
                }

                sha.TransformFinalBlock(new byte[0], 0, 0);
                byte[] actual = sha.Hash;
                for (int i = 0; i < 16; i++)
                {
                    if (actual[i] != payload.Sha256Prefix[i])
                    {
                        throw new InvalidDataException("便携包 SHA-256 校验失败，文件可能下载不完整，请重新下载。");
                    }
                }
            }
        }

        private static string NormalizeEntryPath(string fullName)
        {
            if (string.IsNullOrEmpty(fullName))
            {
                return string.Empty;
            }

            string normalized = fullName.Replace('/', '\\').TrimStart('\\');
            if (normalized.StartsWith("WinFinder\\", StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized.Substring("WinFinder\\".Length);
            }
            else if (string.Equals(normalized, "WinFinder", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            return normalized.TrimEnd('\\');
        }

        private static void CleanupOldRuntimes(string runtimeRoot, string activeDir)
        {
            try
            {
                string activeFull = Path.GetFullPath(activeDir).TrimEnd('\\');
                string[] dirs = Directory.GetDirectories(runtimeRoot);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string candidate = Path.GetFullPath(dirs[i]).TrimEnd('\\');
                    if (string.Equals(candidate, activeFull, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    TryDeleteDirectory(candidate);
                }
            }
            catch
            {
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }

        private static void LaunchWinFinder(string targetDir, string selfExe, string selfDir, List<string> forwardedArgs)
        {
            string exePath = Path.Combine(targetDir, "WinFinder.exe");
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exePath;
            psi.WorkingDirectory = targetDir;
            psi.UseShellExecute = false;
            psi.Arguments = BuildCommandLine(forwardedArgs);
            psi.EnvironmentVariables["WINFINDER_PORTABLE_EXE"] = selfExe;
            psi.EnvironmentVariables["WINFINDER_PORTABLE_DIR"] = selfDir;
            Process.Start(psi);
        }

        private static string BuildCommandLine(List<string> args)
        {
            if (args == null || args.Count == 0)
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < args.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(' ');
                }
                sb.Append(QuoteArgument(args[i]));
            }
            return sb.ToString();
        }

        private static string QuoteArgument(string arg)
        {
            if (string.IsNullOrEmpty(arg))
            {
                return "\"\"";
            }

            bool needsQuotes = false;
            for (int i = 0; i < arg.Length; i++)
            {
                char c = arg[i];
                if (char.IsWhiteSpace(c) || c == '"')
                {
                    needsQuotes = true;
                    break;
                }
            }

            if (!needsQuotes)
            {
                return arg;
            }

            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            for (int i = 0; i < arg.Length; i++)
            {
                char c = arg[i];
                if (c == '\\')
                {
                    backslashes++;
                }
                else if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                }
                else
                {
                    if (backslashes > 0)
                    {
                        sb.Append('\\', backslashes);
                        backslashes = 0;
                    }
                    sb.Append(c);
                }
            }

            if (backslashes > 0)
            {
                sb.Append('\\', backslashes * 2);
            }

            sb.Append('"');
            return sb.ToString();
        }

        private static void ReadExact(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, offset + total, count - total);
                if (read <= 0)
                {
                    throw new EndOfStreamException("读取文件数据失败。");
                }
                total += read;
            }
        }

        private static string BytesToHex(byte[] bytes)
        {
            StringBuilder sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++)
            {
                sb.Append(bytes[i].ToString("x2"));
            }
            return sb.ToString();
        }

        private static void ShowError(string message)
        {
            MessageBox.Show(message, "WinFinder Portable", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal sealed class PayloadInfo
    {
        public readonly long Offset;
        public readonly long Length;
        public readonly byte[] Sha256Prefix;

        public PayloadInfo(long offset, long length, byte[] sha256Prefix)
        {
            Offset = offset;
            Length = length;
            Sha256Prefix = sha256Prefix;
        }
    }

    internal sealed class SubReadStream : Stream
    {
        private readonly Stream _inner;
        private readonly long _baseOffset;
        private readonly long _length;
        private long _position;

        public SubReadStream(Stream inner, long baseOffset, long length)
        {
            _inner = inner;
            _baseOffset = baseOffset;
            _length = length;
            _position = 0;
            _inner.Seek(_baseOffset, SeekOrigin.Begin);
        }

        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return true; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return _length; } }

        public override long Position
        {
            get { return _position; }
            set { Seek(value, SeekOrigin.Begin); }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_position >= _length)
            {
                return 0;
            }

            long remaining = _length - _position;
            int toRead = (int)Math.Min(count, remaining);
            if (_inner.Position != _baseOffset + _position)
            {
                _inner.Seek(_baseOffset + _position, SeekOrigin.Begin);
            }

            int read = _inner.Read(buffer, offset, toRead);
            _position += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            long target;
            if (origin == SeekOrigin.Begin)
            {
                target = offset;
            }
            else if (origin == SeekOrigin.Current)
            {
                target = _position + offset;
            }
            else
            {
                target = _length + offset;
            }

            if (target < 0 || target > _length)
            {
                throw new ArgumentOutOfRangeException("offset");
            }

            _position = target;
            _inner.Seek(_baseOffset + _position, SeekOrigin.Begin);
            return _position;
        }

        public override void Flush() { }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
    }

    internal sealed class SplashForm : Form
    {
        private readonly string _versionLabel;
        private readonly Icon _appIcon;
        private int _percent;
        private string _statusText;
        private volatile bool _closed;

        public SplashForm(string selfExePath, string versionLabel)
        {
            _versionLabel = versionLabel;
            _percent = 0;
            _statusText = "正在初始化便携运行环境（仅首次运行需要解压）...";

            try
            {
                _appIcon = Icon.ExtractAssociatedIcon(selfExePath);
            }
            catch
            {
                _appIcon = null;
            }

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            TopMost = true;
            Text = "WinFinder Portable";
            BackColor = Color.FromArgb(24, 24, 27);
            DoubleBuffered = true;

            float scale = GetDpiScale();
            ClientSize = new Size((int)(420 * scale), (int)(146 * scale));
            if (_appIcon != null)
            {
                Icon = _appIcon;
            }

            ApplyRoundedRegion((int)(16 * scale));
        }

        public void UpdateProgress(int percent, string statusText)
        {
            if (_closed || IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action(delegate()
                    {
                        UpdateProgress(percent, statusText);
                    }));
                }
                catch
                {
                }
                return;
            }

            _percent = Math.Max(0, Math.Min(100, percent));
            if (!string.IsNullOrEmpty(statusText))
            {
                _statusText = statusText;
            }
            Invalidate();
        }

        public void FinishAndClose()
        {
            if (_closed || IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action(FinishAndClose));
                }
                catch
                {
                }
                return;
            }

            _closed = true;
            Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float s = GetDpiScale();
            int pad = (int)(24 * s);
            int w = ClientSize.Width;
            int h = ClientSize.Height;

            using (GraphicsPath borderPath = CreateRoundedRect(new RectangleF(0.5f, 0.5f, w - 1f, h - 1f), 16f * s))
            using (Pen borderPen = new Pen(Color.FromArgb(63, 63, 70), 1f))
            {
                g.DrawPath(borderPen, borderPath);
            }

            int iconSize = (int)(40 * s);
            int textX = pad;
            if (_appIcon != null)
            {
                g.DrawIcon(_appIcon, new Rectangle(pad, pad, iconSize, iconSize));
                textX = pad + iconSize + (int)(14 * s);
            }

            using (Font titleFont = new Font("Segoe UI", 12.5f, FontStyle.Bold))
            using (Font versionFont = new Font("Segoe UI", 8.5f, FontStyle.Regular))
            using (Font statusFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular))
            using (SolidBrush whiteBrush = new SolidBrush(Color.FromArgb(244, 244, 245)))
            using (SolidBrush mutedBrush = new SolidBrush(Color.FromArgb(161, 161, 170)))
            {
                g.DrawString("WinFinder Portable", titleFont, whiteBrush, textX, pad - (int)(1 * s));
                g.DrawString("v" + _versionLabel + " · x64 便携单文件版", versionFont, mutedBrush, textX, pad + (int)(23 * s));

                int statusY = pad + iconSize + (int)(18 * s);
                g.DrawString(_statusText, statusFont, mutedBrush, pad, statusY);

                string pctText = _percent + "%";
                SizeF pctSize = g.MeasureString(pctText, versionFont);
                g.DrawString(pctText, versionFont, whiteBrush, w - pad - pctSize.Width, statusY + (int)(1 * s));
            }

            int barY = h - pad - (int)(10 * s);
            int barW = w - pad * 2;
            int barH = Math.Max(6, (int)(7 * s));
            float barRadius = barH / 2f;

            using (GraphicsPath trackPath = CreateRoundedRect(new RectangleF(pad, barY, barW, barH), barRadius))
            using (SolidBrush trackBrush = new SolidBrush(Color.FromArgb(39, 39, 42)))
            {
                g.FillPath(trackBrush, trackPath);
            }

            float fillW = barW * (_percent / 100f);
            if (fillW >= barH)
            {
                using (GraphicsPath fillPath = CreateRoundedRect(new RectangleF(pad, barY, fillW, barH), barRadius))
                using (SolidBrush fillBrush = new SolidBrush(Color.FromArgb(59, 130, 246)))
                {
                    g.FillPath(fillBrush, fillPath);
                }
            }
        }

        private void ApplyRoundedRegion(int radius)
        {
            using (GraphicsPath path = CreateRoundedRect(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), radius))
            {
                Region = new Region(path);
            }
        }

        private float GetDpiScale()
        {
            using (Graphics g = CreateGraphics())
            {
                return Math.Max(1f, g.DpiX / 96f);
            }
        }

        private static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > bounds.Width) d = bounds.Width;
            if (d > bounds.Height) d = bounds.Height;

            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _appIcon != null)
            {
                _appIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
'@

$stubCode = $stubCodeTemplate.Replace("__ASM_VERSION__", $assemblyVersion).Replace("__INFO_VERSION__", $cleanVersion)
Set-Content -LiteralPath $stubSourcePath -Value $stubCode -Encoding UTF8

Write-Host "=== Step 2: Compiling x64 portable launcher stub ==="
$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/utf8output",
    "/win32icon:$iconPath",
    "/win32manifest:$stubManifestPath",
    "/out:$stubExePath",
    "/reference:System.dll",
    "/reference:System.Core.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:System.IO.Compression.dll",
    "/reference:System.IO.Compression.FileSystem.dll",
    $stubSourcePath
)

& $cscPath @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE."
}

Write-Host "=== Step 3: Assembling single-file portable executable ==="
$releaseExeName = "WinFinder-v$cleanVersion-$Platform-Portable.exe"
$releaseZipName = "WinFinder-v$cleanVersion-$Platform-Portable.zip"
$releaseExePath = Join-Path $DistRoot $releaseExeName
$releaseZipPath = Join-Path $DistRoot $releaseZipName
$checksumsPath = Join-Path $DistRoot "SHA256SUMS.txt"

if (Test-Path -LiteralPath $releaseExePath) {
    Remove-Item -LiteralPath $releaseExePath -Force
}

$stubBytes = [System.IO.File]::ReadAllBytes($stubExePath)
$payloadOffset = [int64]$stubBytes.Length
$payloadLength = (Get-Item -LiteralPath $sourceZip).Length

$sha256 = [System.Security.Cryptography.SHA256]::Create()
$zipHashBytes = $null
try {
    $outStream = [System.IO.File]::Open($releaseExePath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
    try {
        # 1) Write Win32/CLR stub executable
        $outStream.Write($stubBytes, 0, $stubBytes.Length)

        # 2) Stream-copy portable zip payload while computing SHA-256
        $zipStream = [System.IO.File]::OpenRead($sourceZip)
        try {
            $buffer = New-Object byte[] 262144
            while ($true) {
                $read = $zipStream.Read($buffer, 0, $buffer.Length)
                if ($read -le 0) { break }
                $outStream.Write($buffer, 0, $read)
                [void]$sha256.TransformBlock($buffer, 0, $read, $null, 0)
            }
            [void]$sha256.TransformFinalBlock((New-Object byte[] 0), 0, 0)
            $zipHashBytes = $sha256.Hash
        } finally {
            $zipStream.Dispose()
        }

        # 3) Append 48-byte verified footer
        $offsetBytes = [System.BitConverter]::GetBytes([int64]$payloadOffset)
        $lengthBytes = [System.BitConverter]::GetBytes([int64]$payloadLength)
        $magicBytes = [System.Text.Encoding]::ASCII.GetBytes("WINFINDER_SFX_V1")

        $outStream.Write($offsetBytes, 0, 8)
        $outStream.Write($lengthBytes, 0, 8)
        $outStream.Write($zipHashBytes, 0, 16)
        $outStream.Write($magicBytes, 0, 16)
    } finally {
        $outStream.Dispose()
    }
} finally {
    $sha256.Dispose()
}

Copy-Item -LiteralPath $sourceZip -Destination $releaseZipPath -Force

# Clean up temporary build files
Remove-Item -LiteralPath $stagingDir -Recurse -Force

# Generate SHA256SUMS.txt
$exeSha = (Get-FileHash -LiteralPath $releaseExePath -Algorithm SHA256).Hash.ToLowerInvariant()
$zipSha = (Get-FileHash -LiteralPath $releaseZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$checksumLines = @(
    "$exeSha  $releaseExeName",
    "$zipSha  $releaseZipName"
)
Set-Content -LiteralPath $checksumsPath -Value $checksumLines -Encoding ASCII

$result = [ordered]@{
    version         = $cleanVersion
    portableExe     = $releaseExePath
    portableExeMB   = [Math]::Round((Get-Item -LiteralPath $releaseExePath).Length / 1MB, 2)
    portableExeSha  = $exeSha
    portableZip     = $releaseZipPath
    portableZipMB   = [Math]::Round((Get-Item -LiteralPath $releaseZipPath).Length / 1MB, 2)
    portableZipSha  = $zipSha
    checksumsFile   = $checksumsPath
    stubBytes       = $payloadOffset
    payloadBytes    = $payloadLength
}

Write-Host "=== Single-File Portable Build Complete ==="
Write-Host ($result | ConvertTo-Json -Depth 4)
