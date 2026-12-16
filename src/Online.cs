// The online half of Loadout: the catalog, verified downloads, and installing/removing a tool.
//
// Trust model: the catalog is read over HTTPS from the Loadout repository. Every package in it has a
// fixed address in the same GitHub account, a size and a SHA-256. A file that doesn't match is deleted
// and never run. Nothing about the user or the PC is sent anywhere.
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

internal static class Net
{
	public const string Owner = "https://github.com/mickeyperry/";
	public const string CatalogUrl = "https://raw.githubusercontent.com/mickeyperry/loadout/main/app/catalog.json";
	private const int MaxCatalog = 2 * 1024 * 1024;

	static Net()
	{
		// TLS 1.2 only. Adding it to the old defaults (SSL3, TLS 1.0) makes Windows refuse the connection.
		ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
	}

	private static HttpWebRequest Request(string url)
	{
		if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new Exception("Not a secure address: " + url);
		var r = (HttpWebRequest)WebRequest.Create(url);
		r.UserAgent = "Loadout";
		r.Timeout = 20000;
		r.ReadWriteTimeout = 30000;
		return r;
	}

	public static string Catalog()
	{
		string test = Environment.GetEnvironmentVariable("LOADOUT_DEV") == "1" ? Environment.GetEnvironmentVariable("LOADOUT_CATALOG") : null;
		if (test != null) return File.ReadAllText(test, Encoding.UTF8);
		var r = Request(CatalogUrl);
		r.AllowAutoRedirect = false;
		using (var resp = (HttpWebResponse)r.GetResponse())
		{
			if (resp.StatusCode != HttpStatusCode.OK) throw new Exception("GitHub answered " + (int)resp.StatusCode);
			using (var s = resp.GetResponseStream())
			using (var m = new MemoryStream())
			{
				Copy(s, m, MaxCatalog, null);
				return Encoding.UTF8.GetString(m.ToArray());
			}
		}
	}

	private static void Copy(Stream from, Stream to, long max, Action<long> progress)
	{
		var buf = new byte[81920];
		long total = 0;
		int n;
		while ((n = from.Read(buf, 0, buf.Length)) > 0)
		{
			total += n;
			if (total > max) throw new Exception("The download is bigger than it should be.");
			to.Write(buf, 0, n);
			if (progress != null) progress(total);
		}
	}

	public static string Sha256(string file)
	{
		using (var sha = SHA256.Create())
		using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
			return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
	}

	/// <summary>Downloads a package, or reuses the copy on disk. Either way the hash is checked every time.</summary>
	public static string Fetch(Package p, string dir, Action<string> log)
	{
		string file = Path.Combine(dir, p.FileName);
		if (File.Exists(file))
		{
			if (Sha256(file) == p.Sha256) return file;
			File.Delete(file);
		}
		Directory.CreateDirectory(dir);
		string part = file + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part";
		try
		{
			log("Downloading " + p.FileName + " (" + Size(p.Size) + ") from GitHub...");
			try
			{
				using (var resp = Request(p.Url).GetResponse())
				using (var s = resp.GetResponseStream())
				using (var f = File.Create(part))
				{
					int shown = 0;
					Copy(s, f, p.Size, delegate(long done)
					{
						int pct = p.Size > 0 ? (int)(done * 100 / p.Size) : 0;
						if (p.Size > 1500000 && pct >= shown + 25 && pct < 100) { shown = pct - pct % 25; log(shown + "%"); }
					});
				}
			}
			catch (WebException e)
			{
				var http = e.Response as HttpWebResponse;
				throw new Exception(http != null ? "GitHub answered " + (int)http.StatusCode + " for " + p.FileName + ". Try again later." : "Can't reach GitHub. Check your internet connection and try again.");
			}
			if (Sha256(part) != p.Sha256) throw new Exception("The downloaded file doesn't match its checksum, so it was deleted and nothing was installed. Try again.");
			log("Checksum OK");
			File.Move(part, file);
			return file;
		}
		finally
		{
			try { if (File.Exists(part)) File.Delete(part); } catch { }
		}
	}

	private static string Size(long b)
	{
		return b >= 1048576 ? (b / 1048576.0).ToString("0.0") + " MB" : Math.Max(1, b / 1024) + " KB";
	}

	public static void Unzip(string zip, string dir)
	{
		string root = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
		using (var z = ZipFile.OpenRead(zip)) Unzip(z, root);
	}

	public static void Unzip(ZipArchive z, string dir)
	{
		string root = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
		Directory.CreateDirectory(root);
		foreach (var e in z.Entries)
		{
			string to = Path.GetFullPath(Path.Combine(root, e.FullName));
			if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Exception("Unsafe path in the package: " + e.FullName);
			if (e.Name == "") { Directory.CreateDirectory(to); continue; }
			Directory.CreateDirectory(Path.GetDirectoryName(to));
			e.ExtractToFile(to, true);
		}
	}
}

internal class Package
{
	public string Url, Sha256, FileName;
	public long Size;

	/// <summary>Throws unless the entry is complete and points at a release file in our own GitHub account.</summary>
	public static Package From(Dictionary<string, object> d)
	{
		if (d == null) throw new Exception("No package");
		var p = new Package { Url = Tool.S(d, "url") ?? "", Sha256 = (Tool.S(d, "sha256") ?? "").ToLowerInvariant(), Size = Convert.ToInt64(d["size"]) };
		if (!Regex.IsMatch(p.Url, "^" + Regex.Escape(Net.Owner) + @"[A-Za-z0-9._-]+/releases/download/[A-Za-z0-9._-]+/[A-Za-z0-9._-]+$")) throw new Exception("Unexpected package address");
		if (!Regex.IsMatch(p.Sha256, "^[0-9a-f]{64}$") || p.Size <= 0) throw new Exception("Package without a checksum");
		p.FileName = p.Url.Substring(p.Url.LastIndexOf('/') + 1);
		return p;
	}
}

internal class Catalog
{
	public const int Schema = 2;
	public List<Dictionary<string, object>> Raw;
	public List<Tool> Tools = new List<Tool>();
	public string Stamp = "";
	public string SelfVersion;
	public Package Self;

	private static string CacheFile { get { return Path.Combine(Program.CacheDir, "catalog.json"); } }

	private static Catalog Parse(string text)
	{
		var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
		var d = js.Deserialize<Dictionary<string, object>>(text);
		if (Convert.ToInt32(d["schema"]) != Schema) throw new Exception("This catalog needs a newer Loadout");
		var c = new Catalog { Stamp = Tool.S(d, "updated") ?? "" };
		c.Raw = ((ArrayList)d["tools"]).Cast<Dictionary<string, object>>().ToList();
		foreach (var t in c.Raw) c.Tools.Add(new Tool(t));
		if (c.Tools.Count == 0 || c.Tools.Select(t => t.Id).Distinct().Count() != c.Tools.Count) throw new Exception("Broken catalog");
		var self = d.ContainsKey("loadout") ? d["loadout"] as Dictionary<string, object> : null;
		if (self != null) { c.SelfVersion = Tool.S(self, "version"); c.Self = Package.From(self); }
		return c;
	}

	/// <summary>The newest catalog on this PC: the one that came with Loadout, or a later one from GitHub.</summary>
	public static Catalog Load()
	{
		var own = Parse(File.ReadAllText(Path.Combine(Program.AppDir, "catalog.json"), Encoding.UTF8));
		try
		{
			if (File.Exists(CacheFile))
			{
				var c = Parse(File.ReadAllText(CacheFile, Encoding.UTF8));
				if (string.CompareOrdinal(c.Stamp, own.Stamp) > 0) return c;
			}
		}
		catch { }
		return own;
	}

	/// <summary>Gets the current catalog from GitHub. A broken one is ignored and the last good one stays.</summary>
	public static void Refresh()
	{
		string text = Net.Catalog();
		Parse(text);
		Directory.CreateDirectory(Program.CacheDir);
		string tmp = CacheFile + ".tmp";
		File.WriteAllText(tmp, text, new UTF8Encoding(false));
		if (File.Exists(CacheFile)) File.Replace(tmp, CacheFile, null); else File.Move(tmp, CacheFile);
	}

	public bool SelfUpdate
	{
		get { return Program.Installed && Self != null && Tool.CompareVer(SelfVersion, Program.Version) > 0; }
	}

	public Tool Find(string id)
	{
		var t = Tools.FirstOrDefault(x => x.Id == id);
		if (t == null) throw new Exception("Unknown tool " + id);
		return t;
	}

	public Dictionary<string, object> States()
	{
		var d = new Dictionary<string, object>();
		Parallel.ForEach(Tools, t => { var s = t.State(); lock (d) d[t.Id] = s; });
		return d;
	}
}

internal class Tool
{
	public string Id, Repo, Version;
	private readonly Dictionary<string, object> def;
	private readonly Package package;

	public Tool(Dictionary<string, object> d)
	{
		def = d;
		Id = S(d, "id") ?? "";
		Repo = S(d, "repo") ?? "";
		Version = S(d, "version");
		if (!Regex.IsMatch(Id, "^[a-z0-9-]+$") || !Regex.IsMatch(Repo, "^[A-Za-z0-9._-]+$")) throw new Exception("Broken catalog entry");
		package = Package.From(D(d, "package"));
	}

	public string Page { get { return Net.Owner + Repo; } }

	public static string S(Dictionary<string, object> d, string k)
	{
		return d == null || !d.ContainsKey(k) || d[k] == null ? null : Convert.ToString(d[k]);
	}

	private static Dictionary<string, object> D(Dictionary<string, object> d, string k)
	{
		return d.ContainsKey(k) ? d[k] as Dictionary<string, object> : null;
	}

	private static string X(string p) { return p == null ? null : Environment.ExpandEnvironmentVariables(p); }

	// ---------------------------------------------------------------- state

	private static string CepRoot { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Adobe", "CEP", "extensions"); } }

	private string CepDir()
	{
		string name = S(D(def, "detect"), "folder") ?? "";
		if (!Regex.IsMatch(name, "^[A-Za-z0-9][A-Za-z0-9._-]+$")) throw new Exception("Broken catalog entry");
		return Path.Combine(CepRoot, name);
	}

	public Dictionary<string, object> State()
	{
		var det = D(def, "detect");
		string type = S(det, "type"), have = null;
		bool on = false, same = true;
		try
		{
			if (type == "cep")
			{
				string m = Path.Combine(CepDir(), "CSXS", "manifest.xml");
				if (on = File.Exists(m))
				{
					var v = Regex.Match(File.ReadAllText(m), "ExtensionBundleVersion=\"([^\"]+)\"");
					have = v.Success ? v.Groups[1].Value : null;
				}
			}
			else if (type == "reg")
			{
				using (var k = Uninstaller(S(det, "key")))
					if (on = k != null) have = Convert.ToString(k.GetValue("DisplayVersion"));
			}
			else
			{
				string f = X(S(det, "installed"));
				string menu = S(det, "userKey");
				on = File.Exists(f);
				if (on && menu != null)
					using (var k = Registry.CurrentUser.OpenSubKey(menu)) on = k != null;
				if (on)
				{
					if (type == "exe")
					{
						var i = FileVersionInfo.GetVersionInfo(f);
						have = i.FileMajorPart + "." + i.FileMinorPart + "." + i.FileBuildPart;
					}
					else
					{
						same = Net.Sha256(f) == S(det, "sha256");
						have = same ? Version : "older";
					}
				}
			}
		}
		catch (IOException) { }
		catch (UnauthorizedAccessException) { }
		int c = type == "hash" ? (same ? 0 : 1) : CompareVer(Version, have);
		return new Dictionary<string, object>
		{
			{ "status", !on ? "none" : c > 0 ? "update" : "installed" },
			{ "installed", on }, { "installedVersion", have }, { "latestVersion", Version }
		};
	}

	private static RegistryKey Uninstaller(string key)
	{
		if (key == null || key.Contains("\\")) return null;
		string p = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + key;
		return Registry.CurrentUser.OpenSubKey(p) ?? RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(p);
	}

	public static int CompareVer(string a, string b)
	{
		Version x, y;
		return Parse(a, out x) && Parse(b, out y) ? x.CompareTo(y) : 0;
	}

	private static bool Parse(string s, out Version v)
	{
		// always three parts, so 1.2 equals 1.2.0
		var n = Regex.Matches(s ?? "", @"\d+").Cast<Match>().Select(m => m.Value).Take(3).ToList();
		v = null;
		if (n.Count == 0) return false;
		while (n.Count < 3) n.Add("0");
		return System.Version.TryParse(string.Join(".", n), out v);
	}

	public static bool SameFile(string a, string b)
	{
		try { return new FileInfo(a).Length == new FileInfo(b).Length && Net.Sha256(a) == Net.Sha256(b); }
		catch { return true; }
	}

	// ---------------------------------------------------------------- install / uninstall

	/// <summary>Returns null when it went well, otherwise what went wrong.</summary>
	public string Run(string action, Action<string> log)
	{
		var step = D(def, action);
		if (step == null) throw new Exception("No " + action + " step for " + Id);
		string how = S(step, "type"), args = S(step, "args") ?? "";
		double minutes = step.ContainsKey("minutes") ? Convert.ToDouble(step["minutes"]) : 10;
		bool admin = step.ContainsKey("admin") && Convert.ToBoolean(step["admin"]);

		if (action == "uninstall")
		{
			if (how == "cep") { CepRemove(log); return null; }
			if (how == "reg")
			{
				string cmd;
				using (var k = Uninstaller(S(D(def, "detect"), "key"))) cmd = k == null ? null : Convert.ToString(k.GetValue("UninstallString"));
				var m = Regex.Match(cmd ?? "", "^\"?(.+?\\.exe)\"?", RegexOptions.IgnoreCase);
				if (!m.Success) throw new Exception("Windows has no uninstaller for it any more.");
				return Start(m.Groups[1].Value, args, admin, minutes, log);
			}
			if (how == "exe") return Start(X(S(step, "path")), args, admin, minutes, log);
		}

		string dir = Path.Combine(Program.CacheDir, "packages", Id);
		string pack = Net.Fetch(package, dir, log);
		foreach (string old in Directory.GetFiles(dir).Where(f => !f.Equals(pack, StringComparison.OrdinalIgnoreCase)))
			try { File.Delete(old); } catch { }

		string stage = Path.Combine(Program.CacheDir, "stage", Id + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
		try
		{
			Directory.CreateDirectory(stage);
			if (pack.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
			{
				string exe = Path.Combine(stage, Path.GetFileName(pack));
				File.Copy(pack, exe);
				return Start(exe, args, admin, minutes, log);
			}
			Net.Unzip(pack, stage);
			string src = Path.Combine(stage, S(step, "source") ?? "");
			if (how == "cep") { CepInstall(src, step, log); return null; }
			return Start(Path.Combine(stage, S(step, "file")), args, admin, minutes, log);
		}
		finally { try { Wipe(stage); } catch { } }
	}

	private void CepInstall(string src, Dictionary<string, object> step, Action<string> log)
	{
		if (!File.Exists(Path.Combine(src, "CSXS", "manifest.xml"))) throw new Exception("The package has no panel in it.");
		string dst = CepDir(), fresh = Aside("new"), old = Aside("old");
		log("Copying the panel to your Adobe extensions folder...");
		Directory.CreateDirectory(CepRoot);
		CopyDir(src, fresh);
		bool had = Directory.Exists(dst);
		try { if (had) Directory.Move(dst, old); }
		catch (IOException) { Wipe(fresh); throw InUse(); }
		catch (UnauthorizedAccessException) { Wipe(fresh); throw InUse(); }
		try { Directory.Move(fresh, dst); }
		catch { if (had) Directory.Move(old, dst); Wipe(fresh); throw; }
		if (had)
		{
			// things the panel downloaded by itself survive an update
			if (step.ContainsKey("keep") && !IsLink(old))
				foreach (string k in ((ArrayList)step["keep"]).Cast<string>())
					if (Regex.IsMatch(k, "^[A-Za-z0-9_-]+$") && Directory.Exists(Path.Combine(old, k)) && !Directory.Exists(Path.Combine(dst, k)))
						Directory.Move(Path.Combine(old, k), Path.Combine(dst, k));
			try { Wipe(old); } catch { }
		}
		log("Allowing Adobe apps to load it...");
		for (int v = 9; v <= 16; v++)
			using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Adobe\CSXS." + v)) k.SetValue("PlayerDebugMode", "1");
		log("Done.");
	}

	private void CepRemove(Action<string> log)
	{
		string dst = CepDir(), old = Aside("old");
		if (!Directory.Exists(dst)) return;
		log("Removing the panel...");
		try { Directory.Move(dst, old); }
		catch (IOException) { throw InUse(); }
		catch (UnauthorizedAccessException) { throw InUse(); }
		try { Wipe(old); } catch { }
		log("Done.");
	}

	// Next to the extensions folder, not in it: same drive, and Adobe apps don't look there.
	private string Aside(string what)
	{
		return Path.Combine(Path.GetDirectoryName(CepRoot), "loadout-" + what + "-" + Id + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
	}

	private Exception InUse() { return new Exception("The panel is in use. Close " + (S(def, "restart") ?? "the Adobe app") + " and try again."); }

	private static bool IsLink(string d) { return (File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0; }

	public static void CleanStage()
	{
		try { Wipe(Path.Combine(Program.CacheDir, "stage")); } catch { }
	}

	/// <summary>Deletes a folder. A link is only unlinked, what it points to stays.</summary>
	private static void Wipe(string d)
	{
		if (!Directory.Exists(d)) return;
		if (IsLink(d)) { Directory.Delete(d, false); return; }
		foreach (string f in Directory.GetFiles(d)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
		foreach (string s in Directory.GetDirectories(d)) Wipe(s);
		Directory.Delete(d, false);
	}

	private static void CopyDir(string src, string dst)
	{
		Directory.CreateDirectory(dst);
		foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
		foreach (string d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
	}

	private static string Start(string file, string args, bool admin, double minutes, Action<string> log)
	{
		if (file == null || !File.Exists(file)) throw new Exception("Can't find " + file);
		string last = null;
		var si = new ProcessStartInfo { WorkingDirectory = Path.GetDirectoryName(file), FileName = file, Arguments = args };
		if (admin)
		{
			si.UseShellExecute = true;
			si.Verb = "runas";
			log("Windows asks for admin approval...");
		}
		else
		{
			si.UseShellExecute = false;
			si.CreateNoWindow = true;
			si.RedirectStandardOutput = si.RedirectStandardError = true;
			si.StandardOutputEncoding = si.StandardErrorEncoding = Encoding.GetEncoding(437);
			string ext = Path.GetExtension(file).ToLowerInvariant();
			if (ext == ".ps1")
			{
				si.FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
				si.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + file + "\" " + args;
			}
			else if (ext == ".bat" || ext == ".cmd")
			{
				si.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
				si.Arguments = "/d /c \"\"" + file + "\" " + args + " < nul\"";
			}
		}
		using (var p = new Process { StartInfo = si })
		{
			DataReceivedEventHandler line = delegate(object s, DataReceivedEventArgs e)
			{
				string t = e.Data == null ? "" : e.Data.Trim();
				if (t.Length == 0 || t.StartsWith("Press any key", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(t, "^[-=]+$")) return;
				if (Regex.IsMatch(t, "error|fail|could not|can't", RegexOptions.IgnoreCase)) last = t;
				log(t);
			};
			p.OutputDataReceived += line;
			p.ErrorDataReceived += line;
			try { p.Start(); }
			catch (Win32Exception e)
			{
				if (e.NativeErrorCode == 1223) throw new Exception("It needs admin approval, and that was declined. Nothing was changed.");
				throw;
			}
			if (!admin) { p.BeginOutputReadLine(); p.BeginErrorReadLine(); }
			var t0 = Stopwatch.StartNew();
			while (!p.WaitForExit(150))
				if (t0.Elapsed.TotalMinutes > minutes)
				{
					try { Process.Start(new ProcessStartInfo("taskkill.exe", "/t /f /pid " + p.Id) { CreateNoWindow = true, UseShellExecute = false }); } catch { }
					return "It took longer than " + minutes + " minutes, so it was stopped.";
				}
			Thread.Sleep(250);
			return p.ExitCode == 0 ? null : last ?? "The installer stopped with code " + p.ExitCode;
		}
	}

	public bool Launch()
	{
		string f = X(S(def, "launch"));
		if (f == null || !File.Exists(f)) return false;
		Process.Start(new ProcessStartInfo(f) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(f) });
		return true;
	}
}
