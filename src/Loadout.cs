// Loadout: the window, the tray icon, the self-installer and the After Effects library.
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

[assembly: CompilationRelaxations(8)]
[assembly: RuntimeCompatibility(WrapNonExceptionThrows = true)]
[assembly: AssemblyTitle("Loadout")]
[assembly: AssemblyProduct("Loadout - Mickey Perry's tools")]
[assembly: AssemblyCompany("Mickey Perry")]
[assembly: AssemblyFileVersion("2.0.0.0")]
[assembly: AssemblyVersion("2.0.0.0")]
internal class AeInstall
{
	public string Label;

	public string Plugins;

	public string ProgramScripts;

	public string UserScripts;

	public string Presets;

	public static string ProgramFiles
	{
		get
		{
			return Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
		}
	}

	public static List<AeInstall> All()
	{
		string environmentVariable = Environment.GetEnvironmentVariable("LOADOUT_AE_TEST");
		string path = ((environmentVariable != null) ? Path.Combine(environmentVariable, "ProgramFiles") : ProgramFiles);
		string path2 = ((environmentVariable != null) ? Path.Combine(environmentVariable, "Roaming") : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
		string path3 = ((environmentVariable != null) ? Path.Combine(environmentVariable, "Documents") : Environment.GetFolderPath(Environment.SpecialFolder.Personal));
		List<AeInstall> list = new List<AeInstall>();
		string path4 = Path.Combine(path, "Adobe");
		if (!Directory.Exists(path4))
		{
			return list;
		}
		string[] directories = Directory.GetDirectories(path4, "Adobe After Effects*");
		foreach (string text in directories)
		{
			string path5 = Path.Combine(text, "Support Files");
			string text2 = Path.Combine(path5, "AfterFX.exe");
			if (!File.Exists(text2))
			{
				continue;
			}
			string text3 = Path.GetFileName(text).Replace("Adobe After Effects", "").Trim();
			int num = FileVersionInfo.GetVersionInfo(text2).FileMajorPart;
			int result;
			if (num == 0 && int.TryParse(text3, out result))
			{
				num = result - 2000;
			}
			string text4 = Path.Combine(path2, "Adobe", "After Effects");
			string text5 = num + ".0";
			if (Directory.Exists(text4))
			{
				text5 = (from n in Directory.GetDirectories(text4, num + ".*").Select(Path.GetFileName)
					where Regex.IsMatch(n, "^\\d+\\.\\d+$")
					orderby Version.Parse(n) descending
					select n).FirstOrDefault() ?? text5;
			}
			list.Add(new AeInstall
			{
				Label = text3,
				Plugins = Path.Combine(path5, "Plug-ins"),
				ProgramScripts = Path.Combine(path5, "Scripts"),
				UserScripts = Path.Combine(text4, text5, "Scripts"),
				Presets = Path.Combine(path3, "Adobe", "After Effects " + text3, "User Presets")
			});
		}
		return list.OrderByDescending((AeInstall a) => a.Label).ToList();
	}
}
internal class LibItem
{
	public string Id;

	public string Path;

	public string Name;

	public string Version;

	public string Kind;

	public string Note;

	public bool Zip;

	public bool Folder;

	public string Setup;

	public List<LibFile> Files = new List<LibFile>();

	public bool Switchable
	{
		get
		{
			if (!(Kind == "panel"))
			{
				return Kind == "script";
			}
			return true;
		}
	}
}
internal class LibFile
{
	public string Entry;

	public string Rel;

	public string Kind;

	public long Size;

	public bool Main;
}
internal class Library
{
	private readonly string root;

	private readonly string prefix;

	private readonly string dest;

	private static readonly Dictionary<string, object> cache = new Dictionary<string, object>();

	private static readonly string[] Junk = new string[13]
	{
		".txt", ".pdf", ".html", ".htm", ".url", ".rtf", ".md", ".lnk", ".mp4", ".mov",
		".gif", ".ds_store", ".ini"
	};

	private static readonly JavaScriptSerializer js = new JavaScriptSerializer
	{
		MaxJsonLength = int.MaxValue
	};

	private static readonly string[] Order = new string[7] { "plugin", "installer", "panel", "script", "preset", "copy", "other" };

	private static string StateFile
	{
		get
		{
			return Path.Combine(Program.CacheDir, "ae-library.json");
		}
	}

	public Library(UserFolder f)
	{
		root = Path.GetFullPath(f.Path);
		prefix = f.Id;
		dest = (f.Kind == "copy") ? Path.GetFullPath(f.Dest) : null;
	}

	public List<LibItem> Scan()
	{
		List<LibItem> list = new List<LibItem>();
		if (dest != null)
		{
			ScanCopy(list);
		}
		else
		{
			Scan(root, null, list);
		}
		return list.OrderBy((LibItem i) => Array.IndexOf(Order, i.Kind)).ThenBy((LibItem i) => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
	}

	private static bool Hidden(string path)
	{
		string n = Path.GetFileName(path);
		return n.StartsWith("_") || n.StartsWith(".") || n.StartsWith("$") || n.StartsWith("~") || n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || n.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase);
	}

	private static LibItem Unreadable()
	{
		LibItem it = new LibItem();
		it.Kind = "other";
		it.Note = "Loadout can't read this one";
		return it;
	}

	/// <summary>A "copy" folder: every file, folder and zip in it is one item that goes to the destination.</summary>
	private void ScanCopy(List<LibItem> o)
	{
		foreach (string f in Directory.GetFiles(root).Where((string x) => !Hidden(x)))
		{
			LibItem it = new LibItem { Kind = "copy" };
			bool zip = Path.GetExtension(f).Equals(".zip", StringComparison.OrdinalIgnoreCase);
			try
			{
				if (zip)
				{
					using (ZipArchive z = ZipFile.OpenRead(f))
					{
						List<ZipArchiveEntry> all = z.Entries.Where((ZipArchiveEntry e) => e.Name != "" && Safe(e.FullName) && !e.FullName.StartsWith("__MACOSX")).ToList();
						bool own = all.Count > 0 && all.All((ZipArchiveEntry e) => e.FullName.Contains('/')) && all.Select((ZipArchiveEntry e) => e.FullName.Split('/')[0]).Distinct().Count() == 1;
						foreach (ZipArchiveEntry e in all)
						{
							it.Files.Add(Plain(e.FullName, (own ? "" : Path.GetFileNameWithoutExtension(f) + "\\") + e.FullName.Replace('/', '\\'), e.Length));
						}
					}
				}
				else
				{
					it.Files.Add(Plain(f, Path.GetFileName(f), new FileInfo(f).Length));
				}
			}
			catch (Exception)
			{
				it = Unreadable();
			}
			it.Zip = zip;
			Finish(it, f, zip);
			o.Add(it);
		}
		foreach (string d in Directory.GetDirectories(root).Where((string x) => !Hidden(x)))
		{
			LibItem it = new LibItem { Kind = "copy" };
			try
			{
				List<string> all = Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Take(MaxFiles + 1).ToList();
				if (all.Count > MaxFiles)
				{
					it.Kind = "other";
					it.Note = "Too many files in it, copy it by hand";
				}
				else
				{
					it.Files.AddRange(all.Select((string f) => Plain(f, f.Substring(root.TrimEnd('\\').Length + 1), new FileInfo(f).Length)));
				}
			}
			catch (Exception)
			{
				it = Unreadable();
			}
			it.Folder = true;
			Finish(it, d, true);
			o.Add(it);
		}
	}

	private const int MaxFiles = 4000;

	private static LibFile Plain(string entry, string rel, long size)
	{
		return new LibFile { Entry = entry, Rel = rel, Size = size, Kind = "copy", Main = true };
	}

	private void Scan(string dir, string hint, List<LibItem> o)
	{
		string[] files = Directory.GetFiles(dir);
		foreach (string text in files)
		{
			string text2 = Path.GetExtension(text).ToLowerInvariant();
			string fileName = Path.GetFileName(text);
			LibItem libItem = null;
			if (IsAe(text2))
			{
				libItem = FromFiles(text, new LibFile[1]
				{
					new LibFile
					{
						Entry = text,
						Rel = fileName,
						Size = new FileInfo(text).Length
					}
				}, hint);
			}
			else
			{
				switch (text2)
				{
				case ".zip":
					try
					{
						libItem = FromZip(text, hint);
					}
					catch (Exception)
					{
						LibItem libItem3 = new LibItem();
						libItem3.Kind = "other";
						libItem3.Note = "This zip can't be read. It may still be uploading";
						libItem = libItem3;
					}
					break;
				case ".rar":
				case ".7z":
				{
					LibItem libItem2 = new LibItem();
					libItem2.Kind = "other";
					libItem2.Note = "Open it and unpack it by hand";
					libItem = libItem2;
					break;
				}
				}
			}
			if (libItem != null)
			{
				libItem.Zip = text2 == ".zip";
				Finish(libItem, text, text2 == ".zip" || text2 == ".rar" || text2 == ".7z");
				o.Add(libItem);
			}
		}
		string[] directories = Directory.GetDirectories(dir);
		foreach (string d in directories)
		{
			string fileName2 = Path.GetFileName(d);
			if (Hidden(d))
			{
				continue;
			}
			if (Regex.IsMatch(fileName2, "^((ae|after effects)\\s*)?(scripts?|script ?ui( panels?)?|panels?|plug-?ins?|presets?|user presets?|ffx|aex|jsx|after effects|ae)$", RegexOptions.IgnoreCase))
			{
				Scan(d, Regex.IsMatch(fileName2, "panel|script ?ui", RegexOptions.IgnoreCase) ? "panel" : hint, o);
				continue;
			}
			LibItem libItem4;
			try
			{
				libItem4 = FromFiles(d, from f in Walk(d)
					select new LibFile
					{
						Entry = f,
						Rel = f.Substring(d.Length + 1),
						Size = new FileInfo(f).Length
					}, hint);
			}
			catch (Exception)
			{
				libItem4 = Unreadable();
			}
			if (libItem4 != null)
			{
				libItem4.Folder = true;
				Finish(libItem4, d, true);
				o.Add(libItem4);
			}
		}
	}

	private static IEnumerable<string> Walk(string d)
	{
		return Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Take(4000);
	}

	private static bool IsAe(string ext)
	{
		switch (ext)
		{
		default:
			return ext == ".ffx";
		case ".aex":
		case ".jsx":
		case ".jsxbin":
			return true;
		}
	}

	private void Finish(LibItem it, string path, bool package)
	{
		it.Path = path;
		it.Id = prefix + ":" + path.Substring(root.Length).TrimStart('\\');
		string text = ((it.Folder || !package) ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path));
		if (!it.Folder && !package)
		{
			text = Path.GetFileNameWithoutExtension(text);
		}
		Match match = Regex.Match(text, "(?<![A-Za-z0-9])v?(\\d+(?:\\.\\d+)+)", RegexOptions.IgnoreCase);
		it.Version = (match.Success ? match.Groups[1].Value : null);
		string text2 = ((match.Success && match.Index > 1) ? text.Substring(0, match.Index) : text);
		if (package)
		{
			text2 = Regex.Replace(text2, "[ _-]*(installer|setup|windows|win|x64)(?=[ _-]|$)", "", RegexOptions.IgnoreCase);
		}
		text2 = text2.Replace('_', ' ').Trim(' ', '-', '.');
		text2 = Regex.Replace(text2, "(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
		it.Name = ((text2 == "") ? text : Regex.Replace(text2, "\\s+", " "));
	}

	private LibItem FromZip(string zip, string hint)
	{
		FileInfo fileInfo = new FileInfo(zip);
		List<KeyValuePair<string, long>> source = Cached("list|" + zip + "|" + fileInfo.Length + "|" + fileInfo.LastWriteTimeUtc.Ticks, delegate
		{
			using (ZipArchive zipArchive = ZipFile.OpenRead(zip))
			{
				return (from e in zipArchive.Entries
					where e.Name != ""
					select new KeyValuePair<string, long>(e.FullName, e.Length)).ToList();
			}
		});
		return FromFiles(zip, from e in source
			where Safe(e.Key)
			select new LibFile
			{
				Entry = e.Key,
				Rel = e.Key.Replace('/', '\\'),
				Size = e.Value
			}, hint);
	}

	private static bool Safe(string e)
	{
		if (!Path.IsPathRooted(e) && !e.Contains(':'))
		{
			return !e.Split('/', '\\').Contains("..");
		}
		return false;
	}

	private LibItem FromFiles(string source, IEnumerable<LibFile> all, string hint)
	{
		List<LibFile> list = all.Where((LibFile f) => !Regex.IsMatch(f.Rel, "(^|\\\\)(__MACOSX|[^\\\\]+\\.(plugin|app|bundle))(\\\\|$)", RegexOptions.IgnoreCase)).ToList();
		Func<LibFile, string> ext = (LibFile f) => Path.GetExtension(f.Rel).ToLowerInvariant();
		LibItem libItem = new LibItem();
		List<LibFile> list2 = list.Where((LibFile f) => ext(f) == ".aex").ToList();
		if (list2.Count > 0)
		{
			string text = Common(list2);
			foreach (LibFile item in list)
			{
				bool flag = text == "" || item.Rel.StartsWith(text + "\\", StringComparison.OrdinalIgnoreCase);
				if (((flag && (!(text == "") || (item.Rel.Contains('\\') && !Regex.IsMatch(item.Rel, "^(scripts?|presets?)\\\\", RegexOptions.IgnoreCase)))) || !Loose(item, ext(item), source, hint, libItem)) && flag && !Junk.Contains(ext(item)))
				{
					libItem.Files.Add(new LibFile
					{
						Entry = item.Entry,
						Rel = ((text == "") ? item.Rel : item.Rel.Substring(text.Length + 1)),
						Size = item.Size,
						Kind = "plugin",
						Main = (ext(item) == ".aex")
					});
				}
			}
			libItem.Kind = "plugin";
			return libItem;
		}
		List<LibFile> list3 = list.Where((LibFile f) => ext(f) == ".jsx" || ext(f) == ".jsxbin").ToList();
		if (list3.Count > 0)
		{
			if (list3.All((LibFile f) => IsPhotoshop(source, f)))
			{
				libItem.Kind = "other";
				libItem.Note = "A Photoshop script, not for After Effects";
				return libItem;
			}
			string text2 = Common(list3);
			List<LibFile> list4 = list3.OrderBy((LibFile f) => f.Rel.Count((char c) => c == '\\')).ToList();
			int num = list4[0].Rel.Count((char c) => c == '\\');
			bool flag2 = hint == "panel" || list3.Any((LibFile f) => Regex.IsMatch(f.Rel, "ScriptUI", RegexOptions.IgnoreCase)) || list4.Any((LibFile f) => IsPanel(source, f));
			libItem.Kind = (flag2 ? "panel" : "script");
			{
				foreach (LibFile item2 in list)
				{
					if (ext(item2) == ".ffx")
					{
						Loose(item2, ".ffx", source, hint, libItem);
					}
					else if (!Junk.Contains(ext(item2)) && (text2 == "" || item2.Rel.StartsWith(text2 + "\\", StringComparison.OrdinalIgnoreCase)))
					{
						libItem.Files.Add(new LibFile
						{
							Entry = item2.Entry,
							Rel = ((text2 == "") ? item2.Rel : item2.Rel.Substring(text2.Length + 1)),
							Size = item2.Size,
							Kind = libItem.Kind,
							Main = (list3.Contains(item2) && item2.Rel.Count((char c) => c == '\\') == num)
						});
					}
				}
				return libItem;
			}
		}
		foreach (LibFile item3 in list)
		{
			if (ext(item3) == ".ffx")
			{
				Loose(item3, ".ffx", source, hint, libItem);
			}
		}
		if (libItem.Files.Count > 0)
		{
			libItem.Kind = "preset";
			return libItem;
		}
		LibFile libFile = (from f in list
			where ext(f) == ".exe" || ext(f) == ".msi"
			orderby Regex.IsMatch(f.Rel, "setup|install", RegexOptions.IgnoreCase) descending, f.Size descending
			select f).FirstOrDefault();
		if (libFile == null)
		{
			return null;
		}
		libItem.Kind = "installer";
		libItem.Setup = libFile.Entry;
		return libItem;
	}

	private bool Loose(LibFile f, string ext, string source, string hint, LibItem it)
	{
		object obj;
		switch (ext)
		{
		default:
			obj = null;
			break;
		case ".jsx":
		case ".jsxbin":
			obj = ((hint == "panel" || IsPanel(source, f)) ? "panel" : "script");
			break;
		case ".ffx":
			obj = "preset";
			break;
		}
		string text = (string)obj;
		if (text == null)
		{
			return false;
		}
		it.Files.Add(new LibFile
		{
			Entry = f.Entry,
			Rel = Path.GetFileName(f.Rel),
			Size = f.Size,
			Kind = text,
			Main = true
		});
		return true;
	}

	private static string Common(List<LibFile> l)
	{
		List<string> list = Path.GetDirectoryName(l[0].Rel).Split('\\').ToList();
		foreach (LibFile item in l)
		{
			string[] array = Path.GetDirectoryName(item.Rel).Split('\\');
			int i;
			for (i = 0; i < list.Count && i < array.Length && list[i].Equals(array[i], StringComparison.OrdinalIgnoreCase); i++)
			{
			}
			list.RemoveRange(i, list.Count - i);
		}
		return string.Join("\\", list);
	}

	private bool IsPanel(string source, LibFile f)
	{
		return Regex.IsMatch(Source(source, f), "instanceof\\s+Panel\\b");
	}

	private bool IsPhotoshop(string source, LibFile f)
	{
		return Regex.IsMatch(Source(source, f), "#target\\s+[\"']?photoshop|app\\.activeDocument", RegexOptions.IgnoreCase);
	}

	private string Source(string source, LibFile f)
	{
		if (!f.Rel.EndsWith(".jsx", StringComparison.OrdinalIgnoreCase) || f.Size > 4194304)
		{
			return "";
		}
		return Cached("text|" + Key(source, f), () => Encoding.UTF8.GetString(Bytes(source, f)));
	}

	private static string Key(string source, LibFile f)
	{
		string path = (File.Exists(source) ? source : f.Entry);
		return source + "|" + f.Entry + "|" + f.Size + "|" + File.GetLastWriteTimeUtc(path).Ticks;
	}

	private static T Cached<T>(string key, Func<T> make)
	{
		lock (cache)
		{
			object value;
			if (cache.TryGetValue(key, out value))
			{
				return (T)value;
			}
		}
		T val = make();
		lock (cache)
		{
			cache[key] = val;
			return val;
		}
	}

	private static byte[] Bytes(string source, LibFile f)
	{
		if (!source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
		{
			return File.ReadAllBytes(f.Entry);
		}
		using (ZipArchive zipArchive = ZipFile.OpenRead(source))
		{
			using (Stream stream = zipArchive.GetEntry(f.Entry).Open())
			{
				using (MemoryStream memoryStream = new MemoryStream())
				{
					stream.CopyTo(memoryStream);
					return memoryStream.ToArray();
				}
			}
		}
	}

	private static string Hash(byte[] b)
	{
		using (SHA1 sHA = SHA1.Create())
		{
			return Convert.ToBase64String(sHA.ComputeHash(b));
		}
	}

	private static Dictionary<string, List<string>> Installed(AeInstall ae)
	{
		Dictionary<string, List<string>> dictionary = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
		string[] array = new string[5]
		{
			ae.Plugins,
			ae.UserScripts,
			ae.ProgramScripts,
			ae.Presets,
			Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(ae.Plugins))), "Common\\Plug-ins\\7.0\\MediaCore")
		};
		foreach (string dir in array)
		{
			foreach (string item in Files(dir))
			{
				List<string> value;
				if (!dictionary.TryGetValue(Path.GetFileName(item), out value))
				{
					value = (dictionary[Path.GetFileName(item)] = new List<string>());
				}
				value.Add(item);
			}
		}
		return dictionary;
	}

	private static IEnumerable<string> Files(string dir)
	{
		if (!Directory.Exists(dir))
		{
			yield break;
		}
		string[] fs = new string[0];
		string[] ds = new string[0];
		try
		{
			fs = Directory.GetFiles(dir);
			ds = Directory.GetDirectories(dir);
		}
		catch (UnauthorizedAccessException)
		{
		}
		catch (IOException)
		{
		}
		try
		{
			string[] array = fs;
			foreach (string f in array)
			{
				if (IsAe(Path.GetExtension(f).ToLowerInvariant()))
				{
					yield return f;
				}
			}
		}
		finally
		{
		}
		try
		{
			string[] array2 = ds;
			foreach (string d in array2)
			{
				foreach (string item in Files(d))
				{
					yield return item;
				}
			}
		}
		finally
		{
		}
	}

	private static string Folder(AeInstall ae, string kind)
	{
		switch (kind)
		{
		default:
			return ae.UserScripts;
		case "panel":
			return Path.Combine(ae.UserScripts, "ScriptUI Panels");
		case "preset":
			return ae.Presets;
		case "plugin":
			return ae.Plugins;
		}
	}

	private static string FileName(string s)
	{
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		foreach (char oldChar in invalidFileNameChars)
		{
			s = s.Replace(oldChar, ' ');
		}
		return s.Trim();
	}

	private string Target(LibItem it, LibFile f, AeInstall ae, Dictionary<string, List<string>> have, string asKind)
	{
		if (dest != null)
		{
			return Path.Combine(dest, f.Rel);
		}
		string text = f.Kind;
		string text2 = Found(it, f, ae, have, asKind);
		if (text2 != null)
		{
			return text2;
		}
		if (asKind != null && (text == "panel" || text == "script"))
		{
			text = asKind;
		}
		string path = Folder(ae, text);
		if (text == "plugin")
		{
			foreach (LibFile item in it.Files.Where((LibFile x) => x.Main && x.Kind == "plugin"))
			{
				string text3 = Found(it, item, ae, have, null);
				if (text3 != null && text3.EndsWith("\\" + item.Rel, StringComparison.OrdinalIgnoreCase))
				{
					return Path.Combine(text3.Substring(0, text3.Length - item.Rel.Length - 1), f.Rel);
				}
			}
			if (it.Files.Count((LibFile x) => x.Kind == "plugin") > 1 || it.Zip)
			{
				path = Path.Combine(path, FileName(it.Name));
			}
		}
		return Path.Combine(path, f.Rel);
	}

	private string Found(LibItem it, LibFile f, AeInstall ae, Dictionary<string, List<string>> have, string asKind)
	{
		if (dest != null)
		{
			string to = Path.Combine(dest, f.Rel);
			return File.Exists(to) ? to : null;
		}
		List<string> value;
		if (!f.Main || !have.TryGetValue(Path.GetFileName(f.Rel), out value))
		{
			return null;
		}
		if (asKind == null)
		{
			return value[0];
		}
		return value.FirstOrDefault((string p) => Path.GetFileName(Path.GetDirectoryName(p)).Equals("ScriptUI Panels", StringComparison.OrdinalIgnoreCase) == (asKind == "panel"));
	}

	private string StateKey(AeInstall ae, string id)
	{
		return ((dest != null) ? "copy" : ae.Label) + "|" + id;
	}

	public object[] Rows(AeInstall ae)
	{
		Dictionary<string, List<string>> have = ((ae == null || dest != null) ? null : Installed(ae));
		Dictionary<string, string[]> mine = Load();
		return (from i in Scan()
			select Row(i, ae, have, mine)).ToArray();
	}

	private Dictionary<string, object> Row(LibItem it, AeInstall ae, Dictionary<string, List<string>> have, Dictionary<string, string[]> mine)
	{
		string text = "none";
		string p2 = null;
		string version = it.Version;
		if (it.Kind == "other")
		{
			text = "other";
		}
		else if (ae == null && dest == null)
		{
			text = "noae";
		}
		else if (it.Kind == "installer")
		{
			string key = Regex.Replace(it.Name, "[^A-Za-z0-9]", "").ToLowerInvariant();
			KeyValuePair<string, List<string>> keyValuePair = have.FirstOrDefault((KeyValuePair<string, List<string>> h) => key.Length > 2 && h.Key.EndsWith(".aex", StringComparison.OrdinalIgnoreCase) && Regex.Replace(h.Key, "[^A-Za-z0-9]", "").ToLowerInvariant().Contains(key));
			if (keyValuePair.Key != null)
			{
				text = "installed";
				p2 = Path.GetDirectoryName(keyValuePair.Value[0]);
			}
		}
		else
		{
			List<LibFile> source = it.Files.Where((LibFile f) => f.Main).ToList();
			List<string> at = source.Select((LibFile f) => Found(it, f, ae, have, null)).ToList();
			if (at.All((string p) => p != null))
			{
				p2 = Path.GetDirectoryName(at[0]);
				text = (source.Where((LibFile f, int i) => !Same(it, f, at[i])).Any() ? "different" : "installed");
			}
			else if (at.Any((string p) => p != null))
			{
				text = "different";
			}
		}
		string[] value;
		bool flag = (ae != null || dest != null) && mine.TryGetValue(StateKey(ae, it.Id), out value) && value.Any(File.Exists);
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		dictionary.Add("id", it.Id);
		dictionary.Add("name", it.Name);
		dictionary.Add("version", version);
		dictionary.Add("kind", it.Kind);
		dictionary.Add("note", it.Note);
		dictionary.Add("status", text);
		dictionary.Add("where", Short(p2, ae));
		dictionary.Add("ours", flag);
		dictionary.Add("switchable", it.Switchable && text == "none");
		dictionary.Add("file", Path.GetFileName(it.Path));
		dictionary.Add("admin", ae != null && it.Files.Any((LibFile f) => f.Kind == "plugin"));
		return dictionary;
	}

	private static bool Same(LibItem it, LibFile f, string at)
	{
		FileInfo fileInfo = new FileInfo(at);
		if (fileInfo.Length != f.Size)
		{
			return false;
		}
		try
		{
			return Cached("hash|" + Key(it.Path, f), () => Hash(Bytes(it.Path, f))) == Cached("hash|" + at + "|" + fileInfo.LastWriteTimeUtc.Ticks, () => Hash(Shared(at)));
		}
		catch (IOException)
		{
			return true;
		}
		catch (UnauthorizedAccessException)
		{
			return true;
		}
	}

	private static byte[] Shared(string p)
	{
		using (FileStream fileStream = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
		{
			using (MemoryStream memoryStream = new MemoryStream())
			{
				fileStream.CopyTo(memoryStream);
				return memoryStream.ToArray();
			}
		}
	}

	private static string Short(string p, AeInstall ae)
	{
		if (p == null || ae == null)
		{
			return p;
		}
		string text = Path.GetDirectoryName(ae.Plugins) + "\\";
		if (p.StartsWith(text, StringComparison.OrdinalIgnoreCase))
		{
			return p.Substring(text.Length);
		}
		if (p.StartsWith(ae.UserScripts, StringComparison.OrdinalIgnoreCase))
		{
			return "Scripts" + p.Substring(ae.UserScripts.Length);
		}
		if (p.StartsWith(ae.Presets, StringComparison.OrdinalIgnoreCase))
		{
			return "User Presets" + p.Substring(ae.Presets.Length);
		}
		return p;
	}

	private static Dictionary<string, string[]> Load()
	{
		try
		{
			return js.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(StateFile)) ?? new Dictionary<string, string[]>();
		}
		catch
		{
			return new Dictionary<string, string[]>();
		}
	}

	private static void Save(Dictionary<string, string[]> d)
	{
		Directory.CreateDirectory(Program.CacheDir);
		File.WriteAllText(StateFile, js.Serialize(d));
	}

	private LibItem Find(string id)
	{
		LibItem libItem = Scan().FirstOrDefault((LibItem i) => i.Id == id);
		if (libItem == null)
		{
			throw new Exception("That file isn't in the folder any more.");
		}
		return libItem;
	}

	public string PathOf(string id)
	{
		return Find(id).Path;
	}

	private static AeInstall Pick(string label)
	{
		AeInstall aeInstall = AeInstall.All().FirstOrDefault((AeInstall a) => a.Label == label);
		if (aeInstall == null)
		{
			throw new Exception("After Effects " + label + " isn't on this PC.");
		}
		return aeInstall;
	}

	public string Install(string id, string label, string asKind)
	{
		LibItem libItem = Find(id);
		AeInstall aeInstall = ((dest != null) ? null : Pick(label));
		string text = Path.Combine(Path.GetTempPath(), "Loadout", "lib-" + Guid.NewGuid().ToString("N").Substring(0, 8));
		Directory.CreateDirectory(text);
		try
		{
			if (libItem.Kind == "installer")
			{
				return RunSetup(libItem, text);
			}
			if (libItem.Files.Count == 0)
			{
				throw new Exception("There's nothing in it to install.");
			}
			if (asKind != "panel" && asKind != "script")
			{
				asKind = null;
			}
			Dictionary<string, List<string>> have = ((dest != null) ? null : Installed(aeInstall));
			List<string[]> list = new List<string[]>();
			int num = 0;
			foreach (LibFile file in libItem.Files)
			{
				string text2 = Path.Combine(text, num++.ToString());
				string text3 = Target(libItem, file, aeInstall, have, asKind);
				File.WriteAllBytes(text2, Bytes(libItem.Path, file));
				list.Add(new string[3] { text2, text3, dest });
			}
			Dictionary<string, string[]> dictionary = Load();
			string key = StateKey(aeInstall, libItem.Id);
			string[] before;
			if (!dictionary.TryGetValue(key, out before))
			{
				before = new string[0];
			}
			string[] first = (from o in list
				select o[1] into p
				where !File.Exists(p) || before.Contains(p, StringComparer.OrdinalIgnoreCase)
				select p).ToArray();
			string text4 = Path.Combine(Program.CacheDir, "replaced", DateTime.Now.ToString("yyyy-MM-dd_HHmmss"));
			foreach (string[] item in list.Where((string[] o) => File.Exists(o[1]) && Hash(Shared(o[1])) != Hash(File.ReadAllBytes(o[0]))))
			{
				Directory.CreateDirectory(text4);
				File.WriteAllBytes(Path.Combine(text4, Path.GetFileName(item[1])), Shared(item[1]));
			}
			Apply(list, aeInstall, text);
			dictionary[key] = first.Union(before, StringComparer.OrdinalIgnoreCase).ToArray();
			Save(dictionary);
			if (dest != null)
			{
				return "It's in " + dest;
			}
			string text5 = list[libItem.Files.FindIndex((LibFile f) => f.Main)][1];
			return ((libItem.Kind == "plugin") ? "Restart After Effects to load it. " : ((libItem.Kind == "preset") ? "Find it in Effects & Presets. " : ((text5.IndexOf("ScriptUI Panels", StringComparison.OrdinalIgnoreCase) >= 0) ? "Restart After Effects, then look in the Window menu. " : "Restart After Effects, then File > Scripts. "))) + "It's in " + Short(Path.GetDirectoryName(text5), aeInstall);
		}
		finally
		{
			try
			{
				Directory.Delete(text, true);
			}
			catch
			{
			}
		}
	}

	public string Remove(string id, string label)
	{
		AeInstall aeInstall = ((dest != null) ? null : Pick(label));
		Dictionary<string, string[]> dictionary = Load();
		string key = StateKey(aeInstall, id);
		string[] value;
		if (!dictionary.TryGetValue(key, out value))
		{
			throw new Exception("Loadout didn't install this one, so it leaves it alone.");
		}
		string text = Path.Combine(Path.GetTempPath(), "Loadout", "lib-" + Guid.NewGuid().ToString("N").Substring(0, 8));
		Directory.CreateDirectory(text);
		try
		{
			Apply((from f in value.Where(File.Exists)
				select new string[3] { null, f, dest }).ToList(), aeInstall, text);
		}
		finally
		{
			try
			{
				Directory.Delete(text, true);
			}
			catch
			{
			}
		}
		dictionary.Remove(key);
		Save(dictionary);
		return (dest != null) ? ("It's out of " + dest) : "Restart After Effects if it's open";
	}

	private static string RunSetup(LibItem it, string stage)
	{
		string text;
		if (it.Zip)
		{
			string path = Path.Combine(stage, "setup");
			string setup = it.Setup;
			text = Path.GetFullPath(Path.Combine(path, setup));
			using (ZipArchive zipArchive = ZipFile.OpenRead(it.Path))
			{
				foreach (ZipArchiveEntry item in zipArchive.Entries.Where((ZipArchiveEntry e) => e.Name != "" && Safe(e.FullName)))
				{
					string text2 = Path.Combine(path, item.FullName);
					Directory.CreateDirectory(Path.GetDirectoryName(text2));
					item.ExtractToFile(text2, true);
				}
			}
		}
		else
		{
			string directoryName = Path.GetDirectoryName(it.Setup);
			text = Path.Combine(stage, Path.GetFileName(it.Setup));
			string[] files = Directory.GetFiles(directoryName);
			foreach (string text3 in files)
			{
				File.Copy(text3, Path.Combine(stage, Path.GetFileName(text3)), true);
			}
		}
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo(text);
			processStartInfo.UseShellExecute = true;
			processStartInfo.WorkingDirectory = Path.GetDirectoryName(text);
			using (Process process = Process.Start(processStartInfo))
			{
				if (process != null)
				{
					process.WaitForExit();
				}
			}
		}
		catch (Win32Exception e2)
		{
			throw Declined(e2);
		}
		return "The installer has closed. Restart After Effects to load it";
	}

	private static Exception Declined(Win32Exception e)
	{
		if (e.NativeErrorCode != 1223)
		{
			return new Exception(e.Message);
		}
		return new Exception("Windows needs admin approval to write to the Plug-ins folder, and it was declined. Ask IT if you don't have it.");
	}

	private static void Apply(List<string[]> ops, AeInstall ae, string stage)
	{
		List<string[]> list = new List<string[]>();
		foreach (string[] op in ops)
		{
			try
			{
				One(op);
			}
			catch (UnauthorizedAccessException)
			{
				list.Add(op);
			}
		}
		if (list.Count == 0)
		{
			return;
		}
		if (list.Any((string[] o) => !AdminMayTouch(o[1])))
		{
			throw new Exception("Windows doesn't allow writing to " + Path.GetDirectoryName(list[0][1]) + ". Pick a folder you can write to.");
		}
		string text = Path.Combine(stage, "job.json");
		string text2 = Path.Combine(stage, "Loadout.exe");
		File.WriteAllText(text, js.Serialize(list));
		File.Copy(Application.ExecutablePath, text2, true);
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo(text2, "/aefiles \"" + text + "\"");
			processStartInfo.UseShellExecute = true;
			processStartInfo.Verb = "runas";
			processStartInfo.WindowStyle = ProcessWindowStyle.Hidden;
			using (Process process = Process.Start(processStartInfo))
			{
				process.WaitForExit();
				if (process.ExitCode == 0)
				{
					return;
				}
			}
		}
		catch (Win32Exception e)
		{
			throw Declined(e);
		}
		string path = text + ".err";
		throw new Exception(File.Exists(path) ? File.ReadAllText(path) : "The files could not be copied to the Plug-ins folder.");
	}

	private static void One(string[] o)
	{
		string directoryName = Path.GetDirectoryName(o[1]);
		try
		{
			if (o[0] != null)
			{
				Directory.CreateDirectory(directoryName);
				File.Copy(o[0], o[1], true);
				return;
			}
			File.Delete(o[1]);
		}
		catch (IOException)
		{
			throw new Exception("Another program (maybe After Effects) is using " + Path.GetFileName(o[1]) + ". Close it and try again.");
		}
		catch (UnauthorizedAccessException)
		{
			if (File.Exists(o[1]) && InUse(o[1]))
			{
				throw new Exception("Another program (maybe After Effects) is using " + Path.GetFileName(o[1]) + ". Close it and try again.");
			}
			throw;
		}
		string stop = (o.Length > 2) ? o[2] : null;
		while (!(stop != null && Path.GetFullPath(directoryName).TrimEnd('\\').Length <= Path.GetFullPath(stop).TrimEnd('\\').Length) && !Regex.IsMatch(Path.GetFileName(directoryName), "^(Plug-ins|Scripts|ScriptUI Panels|User Presets|Effects|Keyframe|Format|Extensions)$", RegexOptions.IgnoreCase) && Directory.Exists(directoryName) && !Directory.EnumerateFileSystemEntries(directoryName).Any())
		{
			Directory.Delete(directoryName);
			directoryName = Path.GetDirectoryName(directoryName);
		}
	}

	private static bool InUse(string f)
	{
		try
		{
			using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None))
			{
				return false;
			}
		}
		catch (IOException)
		{
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static bool AdminMayTouch(string p)
	{
		string fullPath = Path.GetFullPath(p);
		string text = Path.Combine(AeInstall.ProgramFiles, "Adobe") + "\\";
		if (fullPath.StartsWith(text, StringComparison.OrdinalIgnoreCase))
		{
			return Regex.IsMatch(fullPath.Substring(text.Length), "^Adobe After Effects[^\\\\]*\\\\Support Files\\\\Plug-ins\\\\.+", RegexOptions.IgnoreCase);
		}
		return false;
	}

	public static int Elevated(string job)
	{
		try
		{
			foreach (string[] item in js.Deserialize<List<string[]>>(File.ReadAllText(job)))
			{
				if (!AdminMayTouch(item[1]))
				{
					throw new Exception("Not a Plug-ins folder: " + item[1]);
				}
				One(item);
			}
			return 0;
		}
		catch (Exception ex)
		{
			try
			{
				File.WriteAllText(job + ".err", ex.Message);
			}
			catch
			{
			}
			return 2;
		}
	}

	public static void Test(string[] a)
	{
		string environmentVariable = Environment.GetEnvironmentVariable("LOADOUT_AE_TEST");
		if (environmentVariable == null)
		{
			return;
		}
		// /test-lib <folder> <result.json> [install|remove|as-panel|as-script <relative path>] [<copy destination>]
		Program.CacheDir = Path.Combine(environmentVariable, "cache");
		string value = null;
		string to = (a.Length > 5) ? a[5] : null;
		Library library = new Library(new UserFolder { Id = "test", Path = a[1], Kind = (to == null) ? "ae" : "copy", Dest = to });
		AeInstall ae = AeInstall.All().FirstOrDefault();
		string label = (ae == null) ? null : ae.Label;
		try
		{
			if (a.Length > 4 && a[4] != "")
			{
				string id = "test:" + a[4];
				value = ((a[3] == "remove") ? library.Remove(id, label) : library.Install(id, label, a[3].StartsWith("as-") ? a[3].Substring(3) : null));
			}
		}
		catch (Exception ex)
		{
			value = "FAILED: " + ex.Message;
		}
		File.WriteAllText(a[2], js.Serialize(new Dictionary<string, object>
		{
			{ "msg", value },
			{ "items", library.Rows(ae) }
		}));
	}
}
internal static class Program
{
	public const string Version = "2.0.0";

	public static string ExeDir;

	public static string AppDir;

	public static string CacheDir;

	public static bool Installed;

	private static string MutexName = "Local\\LoadoutHub";

	private static string ShowEventName = "Local\\LoadoutHubShow";

	public static string LocalDir
	{
		get
		{
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Loadout");
		}
	}

	public static string LocalExe
	{
		get
		{
			return Path.Combine(LocalDir, "Loadout.exe");
		}
	}

	[STAThread]
	private static void Main(string[] args)
	{
		ExeDir = Path.GetDirectoryName(Application.ExecutablePath);
		CacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Loadout");
		if (Environment.GetEnvironmentVariable("LOADOUT_DEV") == "1")
		{
			MutexName += "Dev";
			ShowEventName += "Dev";
			CacheDir += "-dev";
		}
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(false);
		Func<string, bool> func = (string s) => args.Any((string x) => x.Equals(s, StringComparison.OrdinalIgnoreCase));
		Installed = string.Equals(Path.GetFullPath(Application.ExecutablePath), Path.GetFullPath(LocalExe), StringComparison.OrdinalIgnoreCase);
		if (args.Length == 2 && args[0] == "/aefiles")
		{
			Environment.ExitCode = Library.Elevated(args[1]);
			return;
		}
		if (args.Length > 2 && args[0] == "/test-lib")
		{
			Library.Test(args);
			return;
		}
		if (func("/uninstall"))
		{
			Installer.Uninstall(func("/quiet"));
			return;
		}
		if (args.Length > 1 && args[0] == "/test-tool" && Environment.GetEnvironmentVariable("LOADOUT_DEV") == "1")
		{
			AppDir = Path.Combine(ExeDir, "app");
			TestTool(args);
			return;
		}
		if (!Installed && !func("/portable"))
		{
			try
			{
				Installer.InstallOrUpdate();
				ProcessStartInfo processStartInfo = new ProcessStartInfo(LocalExe, func("/tray") ? "/tray" : "");
				processStartInfo.WorkingDirectory = LocalDir;
				Process.Start(processStartInfo);
				return;
			}
			catch (Exception ex)
			{
				MessageBox.Show("Couldn't install Loadout on this PC, so it will run from where it is this time.\n\n" + ex.Message, "Loadout", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			}
		}
		try
		{
			AppDir = Path.Combine(ExeDir, "app");
			if (!Directory.Exists(AppDir))
			{
				AppDir = Path.Combine(CacheDir, "app");
				Installer.ExtractApp(AppDir);
			}
		}
		catch (Exception ex3)
		{
			MessageBox.Show("Loadout could not start:\n\n" + ex3.Message, "Loadout", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			return;
		}
		bool createdNew;
		Mutex obj = new Mutex(true, MutexName, out createdNew);
		if (!createdNew)
		{
			try
			{
				EventWaitHandle.OpenExisting(ShowEventName).Set();
				return;
			}
			catch
			{
				return;
			}
		}
		try
		{
			PrepareBinaries();
		}
		catch (Exception ex2)
		{
			MessageBox.Show("Loadout could not start:\n\n" + ex2.Message, "Loadout", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			return;
		}
		AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e)
		{
			string text = Path.Combine(CacheDir, "bin", new AssemblyName(e.Name).Name + ".dll");
			return (!File.Exists(text)) ? null : Assembly.LoadFrom(text);
		};
		EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
		Run(func("/tray"), showEvent);
		GC.KeepAlive(obj);
	}

	/// <summary>Dev only: /test-tool &lt;result.txt&gt; [install|uninstall &lt;id&gt;]. Writes the log and every tool's state.</summary>
	private static void TestTool(string[] a)
	{
		StringBuilder o = new StringBuilder();
		try
		{
			try
			{
				Catalog.Refresh();
			}
			catch (Exception ex)
			{
				o.AppendLine("refresh: " + ex.Message);
			}
			Catalog c = Catalog.Load();
			if (a.Length > 3)
			{
				o.AppendLine("result: " + (c.Find(a[3]).Run(a[2], delegate(string l) { lock (o) { o.AppendLine("  " + l); } }) ?? "OK"));
			}
			foreach (KeyValuePair<string, object> s in c.States())
			{
				Dictionary<string, object> d = (Dictionary<string, object>)s.Value;
				o.AppendLine(s.Key + ": " + d["status"] + " have=" + d["installedVersion"] + " latest=" + d["latestVersion"]);
			}
		}
		catch (Exception ex2)
		{
			o.AppendLine("FAILED: " + ex2.Message);
		}
		File.WriteAllText(a[1], o.ToString());
	}

	private static void PrepareBinaries()
	{
		string text = Path.Combine(AppDir, "bin");
		string text2 = Path.Combine(CacheDir, "bin");
		if (!Directory.Exists(text))
		{
			throw new Exception("Missing folder:\n" + text + "\n\nDownload Loadout again.");
		}
		Directory.CreateDirectory(text2);
		Tool.CleanStage();
		string[] files = Directory.GetFiles(text);
		foreach (string text3 in files)
		{
			string text4 = Path.Combine(text2, Path.GetFileName(text3));
			FileInfo fileInfo = new FileInfo(text3);
			if (File.Exists(text4) && new FileInfo(text4).Length == fileInfo.Length && !(File.GetLastWriteTimeUtc(text4) != fileInfo.LastWriteTimeUtc))
			{
				continue;
			}
			try
			{
				File.Copy(text3, text4, true);
				File.SetLastWriteTimeUtc(text4, fileInfo.LastWriteTimeUtc);
			}
			catch (IOException)
			{
				if (!File.Exists(text4))
				{
					throw;
				}
			}
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void Run(bool hidden, EventWaitHandle showEvent)
	{
		Application.Run(new HubForm(hidden, showEvent));
	}
}
internal static class Installer
{
	private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string UninstallKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Loadout";

	public static string StartMenuLink
	{
		get
		{
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Loadout.lnk");
		}
	}

	public static bool Autostart
	{
		get
		{
			using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
			{
				return registryKey != null && registryKey.GetValue("Loadout") != null;
			}
		}
	}

	/// <summary>The page, the catalog and the WebView2 files travel inside Loadout.exe.</summary>
	public static void ExtractApp(string dst)
	{
		string fresh = dst + ".new";
		string old = dst + ".old";
		if (Directory.Exists(fresh))
		{
			Directory.Delete(fresh, true);
		}
		if (Directory.Exists(old))
		{
			Directory.Delete(old, true);
		}
		using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.zip"))
		{
			if (stream == null)
			{
				throw new Exception("This Loadout.exe is incomplete. Download it again.");
			}
			using (ZipArchive z = new ZipArchive(stream, ZipArchiveMode.Read))
			{
				Net.Unzip(z, fresh);
			}
		}
		if (Directory.Exists(dst))
		{
			Directory.Move(dst, old);
		}
		Directory.Move(fresh, dst);
		try
		{
			if (Directory.Exists(old))
			{
				Directory.Delete(old, true);
			}
		}
		catch (IOException)
		{
		}
	}

	public static bool IsNewer(string srcExe, string dstExe)
	{
		if (!File.Exists(dstExe))
		{
			return true;
		}
		Version result;
		Version result2;
		if (Version.TryParse(FileVersionInfo.GetVersionInfo(srcExe).FileVersion, out result) && Version.TryParse(FileVersionInfo.GetVersionInfo(dstExe).FileVersion, out result2) && result != result2)
		{
			return result > result2;
		}
		return !Tool.SameFile(srcExe, dstExe);
	}

	public static void InstallOrUpdate()
	{
		string text = Application.ExecutablePath;
		Directory.CreateDirectory(Program.CacheDir);
		if (IsNewer(text, Program.LocalExe))
		{
			StopRunning();
			Directory.CreateDirectory(Program.LocalDir);
			ExtractApp(Path.Combine(Program.LocalDir, "app"));
			ReplaceFile(text, Program.LocalExe);
			string[] files = Directory.GetFiles(Program.LocalDir, "*.old");
			foreach (string path in files)
			{
				try
				{
					File.Delete(path);
				}
				catch
				{
				}
			}
		}
		Shortcut(StartMenuLink, Program.LocalExe, "");
		using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Loadout"))
		{
			registryKey.SetValue("DisplayName", "Loadout");
			registryKey.SetValue("DisplayVersion", FileVersionInfo.GetVersionInfo(Program.LocalExe).FileVersion);
			registryKey.SetValue("Publisher", "Mickey Perry");
			registryKey.SetValue("DisplayIcon", Program.LocalExe);
			registryKey.SetValue("InstallLocation", Program.LocalDir);
			registryKey.SetValue("UninstallString", "\"" + Program.LocalExe + "\" /uninstall");
			registryKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
			registryKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
		}
	}

	private static void StopRunning()
	{
		try
		{
			EventWaitHandle.OpenExisting("Local\\LoadoutHubExit").Set();
		}
		catch
		{
		}
		for (int i = 0; i < 50; i++)
		{
			if (RunningLocal().Count <= 0)
			{
				break;
			}
			Thread.Sleep(100);
		}
		foreach (Process item in RunningLocal())
		{
			try
			{
				item.Kill();
				item.WaitForExit(3000);
			}
			catch
			{
			}
		}
	}

	private static List<Process> RunningLocal()
	{
		List<Process> list = new List<Process>();
		int id = Process.GetCurrentProcess().Id;
		Process[] processesByName = Process.GetProcessesByName("Loadout");
		foreach (Process process in processesByName)
		{
			if (process.Id == id)
			{
				continue;
			}
			string text = null;
			try
			{
				StringBuilder stringBuilder = new StringBuilder(1024);
				int size = stringBuilder.Capacity;
				IntPtr intPtr = Native.OpenProcess(4096, false, process.Id);
				if (intPtr != IntPtr.Zero)
				{
					if (Native.QueryFullProcessImageName(intPtr, 0, stringBuilder, ref size))
					{
						text = stringBuilder.ToString();
					}
					Native.CloseHandle(intPtr);
				}
			}
			catch
			{
			}
			if (text == null || string.Equals(text, Program.LocalExe, StringComparison.OrdinalIgnoreCase))
			{
				list.Add(process);
			}
		}
		return list;
	}

	private static void ReplaceFile(string src, string dst)
	{
		try
		{
			File.Copy(src, dst, true);
			return;
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		string text = dst + ".old";
		try
		{
			if (File.Exists(text))
			{
				File.Delete(text);
			}
		}
		catch
		{
			text = dst + "." + DateTime.Now.Ticks + ".old";
		}
		File.Move(dst, text);
		File.Copy(src, dst, true);
	}

	public static void SetAutostart(bool on)
	{
		using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
		{
			if (on)
			{
				registryKey.SetValue("Loadout", "\"" + Program.LocalExe + "\" /tray");
			}
			else if (registryKey.GetValue("Loadout") != null)
			{
				registryKey.DeleteValue("Loadout");
			}
		}
	}

	public static void Shortcut(string lnkPath, string target, string args)
	{
		Type typeFromProgID = Type.GetTypeFromProgID("WScript.Shell");
		object target2 = Activator.CreateInstance(typeFromProgID);
		object obj = typeFromProgID.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, target2, new object[1] { lnkPath });
		Type type = obj.GetType();
		type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, obj, new object[1] { target });
		type.InvokeMember("Arguments", BindingFlags.SetProperty, null, obj, new object[1] { args });
		type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, obj, new object[1] { Path.GetDirectoryName(target) });
		type.InvokeMember("IconLocation", BindingFlags.SetProperty, null, obj, new object[1] { target + ",0" });
		type.InvokeMember("Description", BindingFlags.SetProperty, null, obj, new object[1] { "Loadout - Mickey Perry's tools" });
		type.InvokeMember("Save", BindingFlags.InvokeMethod, null, obj, null);
	}

	public static void Uninstall(bool quiet)
	{
		if (quiet || MessageBox.Show("Remove Loadout from this PC?\n\nThe tools you equipped stay installed.", "Loadout", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
		{
			StopRunning();
			SetAutostart(false);
			try
			{
				File.Delete(StartMenuLink);
			}
			catch
			{
			}
			try
			{
				Registry.CurrentUser.DeleteSubKeyTree("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Loadout", false);
			}
			catch
			{
			}
			ProcessStartInfo processStartInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"" + Program.LocalDir + "\"");
			processStartInfo.CreateNoWindow = true;
			processStartInfo.UseShellExecute = false;
			Process.Start(processStartInfo);
			if (!quiet)
			{
				MessageBox.Show("Loadout was removed. You can get it again at github.com/mickeyperry/loadout", "Loadout");
			}
		}
	}
}
internal class HubForm : Form
{
	private WebView2 web;

	private Catalog catalog;

	private readonly JavaScriptSerializer json = new JavaScriptSerializer
	{
		MaxJsonLength = int.MaxValue
	};

	private bool busy;

	private bool allowShow;

	private bool exiting;

	private bool webStarted;

	private bool toldAboutTray;

	private NotifyIcon tray;

	private ToolStripMenuItem autostartItem;

	private Action balloonAction;

	private string pendingSelect;

	private readonly HashSet<string> notified = new HashSet<string>();

	private readonly System.Windows.Forms.Timer checkTimer = new System.Windows.Forms.Timer
	{
		Interval = 21600000
	};

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams createParams = base.CreateParams;
			createParams.Style |= 393216;
			createParams.ClassStyle |= 131072;
			return createParams;
		}
	}

	private static string ShortcutPath
	{
		get
		{
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Loadout.lnk");
		}
	}

	public HubForm(bool hidden, EventWaitHandle showEvent)
	{
		//IL_013f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0145: Expected O, but got Unknown
		HubForm hubForm = this;
		allowShow = !hidden;
		Text = "Loadout";
		base.FormBorderStyle = FormBorderStyle.None;
		base.StartPosition = FormStartPosition.CenterScreen;
		BackColor = Color.FromArgb(235, 233, 225);
		MinimumSize = new Size(980, 640);
		Rectangle workingArea = Screen.PrimaryScreen.WorkingArea;
		base.Size = new Size(Math.Min(1240, workingArea.Width - 80), Math.Min(800, workingArea.Height - 60));
		DoubleBuffered = true;
		base.Padding = new Padding(1);
		try
		{
			base.Icon = new Icon(Path.Combine(Program.AppDir, "assets", "loadout.ico"));
		}
		catch
		{
		}
		WebView2 val = new WebView2();
		((Control)(object)val).Dock = DockStyle.Fill;
		val.DefaultBackgroundColor = Color.FromArgb(235, 233, 225);
		web = val;
		base.Controls.Add((Control)(object)web);
		base.Load += async delegate
		{
			if (!webStarted)
			{
				webStarted = true;
				await InitWeb();
			}
		};
		BuildTray();
		Thread thread = new Thread((ThreadStart)delegate
		{
			while (true)
			{
				showEvent.WaitOne();
				try
				{
					hubForm.BeginInvoke(new Action(hubForm.ShowHub));
				}
				catch
				{
					break;
				}
			}
		})
		{
			IsBackground = true
		};
		thread.Start();
		EventWaitHandle exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\LoadoutHubExit");
		Thread thread2 = new Thread((ThreadStart)delegate
		{
			exitEvent.WaitOne();
			try
			{
				hubForm.BeginInvoke(new Action(hubForm.ExitApp));
			}
			catch
			{
			}
		});
		thread2.IsBackground = true;
		thread2.Start();
		checkTimer.Tick += delegate
		{
			CheckUpdates();
		};
		checkTimer.Start();
		System.Windows.Forms.Timer first = new System.Windows.Forms.Timer
		{
			Interval = 15000
		};
		first.Tick += delegate
		{
			first.Stop();
			hubForm.CheckUpdates();
		};
		first.Start();
	}

	private void BuildTray()
	{
		ContextMenuStrip contextMenuStrip = new ContextMenuStrip();
		contextMenuStrip.Items.Add("Open Loadout", null, delegate
		{
			ShowHub();
		}).Font = new Font(contextMenuStrip.Font, FontStyle.Bold);
		contextMenuStrip.Items.Add("Check for updates now", null, delegate
		{
			CheckUpdates(true);
		});
		contextMenuStrip.Items.Add(new ToolStripSeparator());
		if (Program.Installed)
		{
			autostartItem = new ToolStripMenuItem("Start with Windows", null, delegate
			{
				Installer.SetAutostart(!Installer.Autostart);
				autostartItem.Checked = Installer.Autostart;
			});
			autostartItem.Checked = Installer.Autostart;
			contextMenuStrip.Items.Add(autostartItem);
			contextMenuStrip.Items.Add("Uninstall Loadout...", null, delegate
			{
				Process.Start(new ProcessStartInfo(Program.LocalExe, "/uninstall")
				{
					UseShellExecute = false,
					WorkingDirectory = Path.GetTempPath()
				});
			});
			contextMenuStrip.Items.Add(new ToolStripSeparator());
		}
		contextMenuStrip.Items.Add("Exit", null, delegate
		{
			ExitApp();
		});
		tray = new NotifyIcon
		{
			Text = "Loadout",
			Icon = (base.Icon ?? SystemIcons.Application),
			ContextMenuStrip = contextMenuStrip,
			Visible = true
		};
		tray.MouseClick += delegate(object s, MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Left)
			{
				ShowHub();
			}
		};
		tray.BalloonTipClicked += delegate
		{
			Action action = balloonAction;
			balloonAction = null;
			if (action != null)
			{
				action();
			}
		};
	}

	private void Balloon(string title, string text, Action onClick)
	{
		balloonAction = onClick;
		tray.ShowBalloonTip(6000, title, text, ToolTipIcon.Info);
	}

	public void ShowHub()
	{
		allowShow = true;
		Show();
		if (base.WindowState == FormWindowState.Minimized)
		{
			base.WindowState = FormWindowState.Normal;
		}
		Activate();
		Native.SetForegroundWindow(base.Handle);
	}

	private void ExitApp()
	{
		exiting = true;
		tray.Visible = false;
		Application.Exit();
	}

	protected override void SetVisibleCore(bool value)
	{
		if (!allowShow)
		{
			value = false;
			if (!base.IsHandleCreated)
			{
				CreateHandle();
			}
		}
		base.SetVisibleCore(value);
	}

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		if (!exiting && e.CloseReason != CloseReason.WindowsShutDown && e.CloseReason != CloseReason.TaskManagerClosing && e.CloseReason != CloseReason.ApplicationExitCall)
		{
			e.Cancel = true;
			Hide();
			if (!toldAboutTray)
			{
				toldAboutTray = true;
				Balloon("Loadout is still here", "It checks for tool updates from the tray. Right-click the icon to exit.", ShowHub);
			}
		}
		else
		{
			tray.Visible = false;
			base.OnFormClosing(e);
		}
	}

	private async void CheckUpdates(bool manual = false)
	{
		try
		{
			if (busy)
			{
				return;
			}
			try
			{
				await Task.Run(delegate { Catalog.Refresh(); });
			}
			catch (Exception)
			{
				if (manual)
				{
					Balloon("Can't reach GitHub", "Check your internet connection and try again.", null);
					return;
				}
			}
			if (busy)
			{
				return;
			}
			Catalog cat = await Task.Run(() => Catalog.Load());
			Dictionary<string, object> states = await Task.Run(() => cat.States());
			List<string> ready = new List<string>();
			foreach (Dictionary<string, object> item2 in cat.Raw)
			{
				string text = Tool.S(item2, "id");
				Dictionary<string, object> dictionary = states[text] as Dictionary<string, object>;
				if (dictionary != null && !(Convert.ToString(dictionary["status"]) != "update"))
				{
					string item = text + "@" + Convert.ToString(dictionary["latestVersion"]);
					if (manual || notified.Add(item))
					{
						ready.Add(text);
					}
				}
			}
			if (cat.SelfUpdate && (manual || notified.Add("self@" + cat.SelfVersion)))
			{
				Balloon("Loadout " + cat.SelfVersion + " is out", "Click to update and restart Loadout.", async delegate
				{
					try
					{
						await SelfUpdate();
					}
					catch (Exception ex)
					{
						Balloon("Loadout didn't update", ex.Message, null);
					}
				});
				Post(new Dictionary<string, object> { { "event", "selfupdate" }, { "version", cat.SelfVersion } });
			}
			else if (ready.Count > 0)
			{
				string text2 = string.Join(", ", ready.Select((string id) => Tool.S(cat.Raw.First((Dictionary<string, object> x) => Tool.S(x, "id") == id), "name")));
				string first = ready[0];
				Balloon((ready.Count == 1) ? ("Update ready: " + text2) : (ready.Count + " tool updates ready"), text2 + ". Click to open Loadout.", delegate
				{
					pendingSelect = first;
					ShowHub();
					Post(new Dictionary<string, object>
					{
						{ "event", "select" },
						{ "tool", first }
					});
				});
			}
			else if (manual)
			{
				Balloon("All up to date", "Every tool you have is the latest version.", null);
			}
			if (catalog != null && web.CoreWebView2 != null)
			{
				bool changed = cat.Stamp != catalog.Stamp;
				catalog = cat;
				Post(new Dictionary<string, object>
				{
					{ "event", "states" },
					{ "states", states },
					{ "tools", changed ? cat.Raw : null }
				});
			}
		}
		catch
		{
		}
	}

	/// <summary>Downloads the new Loadout.exe, checks it and starts it. It replaces this one and restarts.</summary>
	private async Task SelfUpdate()
	{
		if (busy)
		{
			throw new Exception("Another install is still running.");
		}
		busy = true;
		try
		{
			Catalog cat = Catalog.Load();
			if (!cat.SelfUpdate)
			{
				return;
			}
			string exe = await Task.Run(() => Net.Fetch(cat.Self, Path.Combine(Program.CacheDir, "update"), delegate { }));
			Process.Start(exe);
		}
		finally
		{
			busy = false;
		}
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		int val = 2;
		Native.DwmSetWindowAttribute(base.Handle, 33, ref val, 4);
		int val2 = 1;
		Native.DwmSetWindowAttribute(base.Handle, 20, ref val2, 4);
		Native.MARGINS mARGINS = default(Native.MARGINS);
		mARGINS.L = 0;
		mARGINS.R = 0;
		mARGINS.T = 0;
		mARGINS.B = 1;
		Native.MARGINS m = mARGINS;
		Native.DwmExtendFrameIntoClientArea(base.Handle, ref m);
	}

	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 131 && m.WParam != IntPtr.Zero)
		{
			if (base.WindowState == FormWindowState.Maximized)
			{
				Native.NCCALCSIZE_PARAMS structure = (Native.NCCALCSIZE_PARAMS)Marshal.PtrToStructure(m.LParam, typeof(Native.NCCALCSIZE_PARAMS));
				Rectangle workingArea = Screen.FromHandle(base.Handle).WorkingArea;
				structure.r0 = new Native.RECT
				{
					L = workingArea.Left,
					T = workingArea.Top,
					R = workingArea.Right,
					B = workingArea.Bottom
				};
				Marshal.StructureToPtr(structure, m.LParam, false);
			}
			m.Result = IntPtr.Zero;
			return;
		}
		base.WndProc(ref m);
		if (m.Msg == 132 && base.WindowState == FormWindowState.Normal)
		{
			Point point = PointToClient(new Point((short)(m.LParam.ToInt64() & 0xFFFF), (short)((m.LParam.ToInt64() >> 16) & 0xFFFF)));
			int num = 7;
			bool flag = point.X < num;
			bool flag2 = point.X >= base.ClientSize.Width - num;
			bool flag3 = point.Y < num;
			bool flag4 = point.Y >= base.ClientSize.Height - num;
			if (flag3 && flag)
			{
				m.Result = (IntPtr)13;
			}
			else if (flag3 && flag2)
			{
				m.Result = (IntPtr)14;
			}
			else if (flag4 && flag)
			{
				m.Result = (IntPtr)16;
			}
			else if (flag4 && flag2)
			{
				m.Result = (IntPtr)17;
			}
			else if (flag)
			{
				m.Result = (IntPtr)10;
			}
			else if (flag2)
			{
				m.Result = (IntPtr)11;
			}
			else if (flag3)
			{
				m.Result = (IntPtr)12;
			}
			else if (flag4)
			{
				m.Result = (IntPtr)15;
			}
		}
	}

	private async Task InitWeb()
	{
		try
		{
			CoreWebView2Environment.SetLoaderDllFolderPath(Path.Combine(Program.CacheDir, "bin"));
			string dbg = ((Environment.GetEnvironmentVariable("LOADOUT_DEV") == "1") ? "--remote-debugging-port=9333" : null);
			CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync((string)null, Path.Combine(Program.CacheDir, "WebView2"), new CoreWebView2EnvironmentOptions(dbg, (string)null, (string)null, false, (List<CoreWebView2CustomSchemeRegistration>)null));
			await web.EnsureCoreWebView2Async(env);
		}
		catch (Exception ex)
		{
			DialogResult dialogResult = MessageBox.Show("Loadout needs the Microsoft Edge WebView2 Runtime (it comes with Windows 11).\n\n" + ex.Message + "\n\nOpen the download page? (installs without admin)", "Loadout", MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation);
			if (dialogResult == DialogResult.Yes)
			{
				Process.Start("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
			}
			Close();
			return;
		}
		CoreWebView2 cw = web.CoreWebView2;
		bool dev = Environment.GetEnvironmentVariable("LOADOUT_DEV") == "1";
		cw.Settings.AreDevToolsEnabled = dev;
		cw.Settings.AreDefaultContextMenusEnabled = dev;
		cw.Settings.IsStatusBarEnabled = false;
		cw.Settings.IsZoomControlEnabled = false;
		cw.Settings.AreBrowserAcceleratorKeysEnabled = dev;
		cw.SetVirtualHostNameToFolderMapping("loadout.app", Program.AppDir, (CoreWebView2HostResourceAccessKind)1);
		cw.WebMessageReceived += OnMessage;
		cw.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e)
		{
			e.Handled = true;
			OpenUrl(e.Uri);
		};
		cw.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs e)
		{
			if (!e.Uri.StartsWith("https://loadout.app/", StringComparison.OrdinalIgnoreCase))
			{
				e.Cancel = true;
				OpenUrl(e.Uri);
			}
		};
		cw.Navigate("https://loadout.app/web/index.html");
	}

	private static void OpenUrl(string u)
	{
		if (u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
		{
			try
			{
				Process.Start(u);
			}
			catch
			{
			}
		}
	}

	private void Post(object o)
	{
		if (web.CoreWebView2 != null)
		{
			web.CoreWebView2.PostWebMessageAsJson(json.Serialize(o));
		}
	}

	private void Reply(object id, object data)
	{
		Post(new Dictionary<string, object>
		{
			{ "reply", id },
			{ "ok", true },
			{ "data", data }
		});
	}

	private void Fail(object id, string err)
	{
		Post(new Dictionary<string, object>
		{
			{ "reply", id },
			{ "ok", false },
			{ "error", err }
		});
	}

	private async void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
	{
		Dictionary<string, object> msg;
		try
		{
			msg = json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
		}
		catch
		{
			return;
		}
		object id = (msg.ContainsKey("id") ? msg["id"] : null);
		string cmd = (msg.ContainsKey("cmd") ? Convert.ToString(msg["cmd"]) : "");
		string toolId = (msg.ContainsKey("tool") ? Convert.ToString(msg["tool"]) : null);
		try
		{
			switch (cmd)
			{
			case "drag":
				Native.ReleaseCapture();
				Native.SendMessage(base.Handle, 161, (IntPtr)2, IntPtr.Zero);
				break;
			case "resize":
				if (base.WindowState == FormWindowState.Normal)
				{
					int ht = Convert.ToInt32(msg["edge"]);
					if (ht >= 10 && ht <= 17)
					{
						Native.ReleaseCapture();
						Native.SendMessage(base.Handle, 161, (IntPtr)ht, IntPtr.Zero);
					}
				}
				break;
			case "min":
				base.WindowState = FormWindowState.Minimized;
				break;
			case "max":
				base.WindowState = ((base.WindowState != FormWindowState.Maximized) ? FormWindowState.Maximized : FormWindowState.Normal);
				break;
			case "close":
				Close();
				break;
			case "autostart":
				if (msg.ContainsKey("on"))
				{
					Installer.SetAutostart(Convert.ToBoolean(msg["on"]));
				}
				if (autostartItem != null)
				{
					autostartItem.Checked = Installer.Autostart;
				}
				Reply(id, Installer.Autostart);
				break;
			case "selfupdate":
				await SelfUpdate();
				Reply(id, true);
				break;
			case "init":
				catalog = Catalog.Load();
				Reply(id, new Dictionary<string, object>
				{
					{ "version", Program.Version },
					{
						"user",
						FriendlyUser()
					},
					{ "tools", catalog.Raw },
					{
						"states",
						await Task.Run(() => catalog.States())
					},
					{
						"shortcut",
						File.Exists(ShortcutPath)
					},
					{
						"installed",
						Program.Installed
					},
					{
						"autostart",
						Program.Installed && Installer.Autostart
					},
					{ "select", pendingSelect }
				});
				pendingSelect = null;
				break;
			case "states":
				Reply(id, await Task.Run(() => catalog.States()));
				break;
			case "install":
			case "uninstall":
				if (busy)
				{
					Fail(id, "Another install is still running.");
					break;
				}
				busy = true;
				try
				{
					Tool t = catalog.Find(toolId);
					Action<string> log = delegate(string line)
					{
						BeginInvoke((Action)delegate
						{
							Post(new Dictionary<string, object>
							{
								{ "event", "log" },
								{ "tool", toolId },
								{ "line", line }
							});
						});
					};
					string res = await Task.Run(() => t.Run(cmd, log));
					Dictionary<string, object> st = await Task.Run(() => t.State());
					Reply(id, new Dictionary<string, object>
					{
						{ "error", res },
						{ "state", st }
					});
					break;
				}
				finally
				{
					busy = false;
				}
			case "lib":
				Reply(id, await Task.Run(() => Folders.State(S(msg, "version"))));
				break;
			case "lib-install":
			case "lib-remove":
				if (busy)
				{
					Fail(id, "Another install is still running.");
					break;
				}
				busy = true;
				try
				{
					string item = S(msg, "item");
					string done = await Task.Run(() => (!(cmd == "lib-remove")) ? Folders.Of(item).Install(item, S(msg, "version"), S(msg, "as")) : Folders.Of(item).Remove(item, S(msg, "version")));
					Reply(id, new Dictionary<string, object>
					{
						{ "text", done },
						{
							"lib",
							await Task.Run(() => Folders.State(S(msg, "version")))
						}
					});
					break;
				}
				finally
				{
					busy = false;
				}
			case "lib-open":
				Process.Start("explorer.exe", (S(msg, "item") == null) ? ("\"" + Folders.Get(S(msg, "folder")).Path + "\"") : ("/select,\"" + Folders.Of(S(msg, "item")).PathOf(S(msg, "item")) + "\""));
				Reply(id, true);
				break;
			case "pick-folder":
				Reply(id, FolderPicker.Show(base.Handle, S(msg, "title") ?? "Pick a folder"));
				break;
			case "folder-add":
				Folders.Add(S(msg, "path"), S(msg, "kind"), S(msg, "dest"));
				Reply(id, await Task.Run(() => Folders.State(S(msg, "version"))));
				break;
			case "folder-forget":
				Folders.Forget(S(msg, "folder"));
				Reply(id, await Task.Run(() => Folders.State(S(msg, "version"))));
				break;
			case "page":
				OpenUrl((toolId == null) ? (Net.Owner + "loadout") : catalog.Find(toolId).Page);
				Reply(id, true);
				break;
			case "launch":
				Reply(id, catalog.Find(toolId).Launch());
				break;
			case "shortcut":
				CreateShortcut();
				Reply(id, File.Exists(ShortcutPath));
				break;
			default:
				Fail(id, "unknown command " + cmd);
				break;
			}
		}
		catch (Exception ex)
		{
			Fail(id, ex.Message);
		}
	}

	private static string S(Dictionary<string, object> d, string k)
	{
		return Tool.S(d, k);
	}

	private static string FriendlyUser()
	{
		string userName = Environment.UserName;
		Match match = Regex.Match(userName, "^[A-Z][a-z]+");
		if (match.Success)
		{
			return match.Value;
		}
		userName = userName.Split('.', '_', ' ')[0];
		if (userName.Length <= 0)
		{
			return "there";
		}
		return char.ToUpper(userName[0]) + userName.Substring(1);
	}

	private static void CreateShortcut()
	{
		Type typeFromProgID = Type.GetTypeFromProgID("WScript.Shell");
		object target = Activator.CreateInstance(typeFromProgID);
		object obj = typeFromProgID.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, target, new object[1] { ShortcutPath });
		Type type = obj.GetType();
		type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, obj, new object[1] { Application.ExecutablePath });
		type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, obj, new object[1] { Program.ExeDir });
		type.InvokeMember("IconLocation", BindingFlags.SetProperty, null, obj, new object[1] { Application.ExecutablePath + ",0" });
		type.InvokeMember("Description", BindingFlags.SetProperty, null, obj, new object[1] { "Loadout - Mickey Perry's tools" });
		type.InvokeMember("Save", BindingFlags.InvokeMethod, null, obj, null);
	}
}
internal static class Native
{
	public struct MARGINS
	{
		public int L;

		public int R;

		public int T;

		public int B;
	}

	public struct RECT
	{
		public int L;

		public int T;

		public int R;

		public int B;
	}

	public struct NCCALCSIZE_PARAMS
	{
		public RECT r0;

		public RECT r1;

		public RECT r2;

		public IntPtr pos;
	}

	[DllImport("dwmapi.dll")]
	public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

	[DllImport("dwmapi.dll")]
	public static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);

	[DllImport("user32.dll")]
	public static extern bool ReleaseCapture();

	[DllImport("user32.dll")]
	public static extern bool SetForegroundWindow(IntPtr h);

	[DllImport("kernel32.dll")]
	public static extern IntPtr OpenProcess(int access, bool inherit, int pid);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	public static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);

	[DllImport("kernel32.dll")]
	public static extern bool CloseHandle(IntPtr h);

	[DllImport("user32.dll")]
	public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
}
