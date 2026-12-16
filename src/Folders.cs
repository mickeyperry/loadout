// "My folders": folders the user adds. An After Effects folder is sorted into Plug-ins, Scripts,
// ScriptUI Panels and User Presets. Any other folder is copied to a destination the user picks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

internal class UserFolder
{
	public string Id { get; set; }
	public string Path { get; set; }
	public string Kind { get; set; }
	public string Dest { get; set; }
}

internal static class Folders
{
	private static readonly JavaScriptSerializer js = new JavaScriptSerializer();
	private static string FileName { get { return Path.Combine(Program.CacheDir, "folders.json"); } }

	public static List<UserFolder> Load()
	{
		if (!File.Exists(FileName)) return new List<UserFolder>();
		try { return js.Deserialize<List<UserFolder>>(File.ReadAllText(FileName, Encoding.UTF8)) ?? new List<UserFolder>(); }
		catch (ArgumentException)
		{
			File.Copy(FileName, FileName + ".broken", true);
			return new List<UserFolder>();
		}
	}

	private static void Save(List<UserFolder> l)
	{
		Directory.CreateDirectory(Program.CacheDir);
		string tmp = FileName + ".tmp";
		File.WriteAllText(tmp, js.Serialize(l), new UTF8Encoding(false));
		if (File.Exists(FileName)) File.Replace(tmp, FileName, null); else File.Move(tmp, FileName);
	}

	private static string Norm(string p) { return Path.GetFullPath(p).TrimEnd('\\') + "\\"; }

	private static bool Inside(string a, string b) { return Norm(a).StartsWith(Norm(b), StringComparison.OrdinalIgnoreCase); }

	private static void Check(string p)
	{
		if (string.IsNullOrEmpty(p) || !Path.IsPathRooted(p) || !Directory.Exists(p)) throw new Exception("That folder doesn't exist.");
		string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		if (Inside(p, win) || Inside(win, p)) throw new Exception("Pick a folder of your own, not a whole system drive or a Windows folder.");
	}

	public static void Add(string path, string kind, string dest)
	{
		Check(path);
		if (kind != "copy") { kind = "ae"; dest = null; }
		else
		{
			Check(dest);
			if (Inside(path, dest) || Inside(dest, path)) throw new Exception("The two folders can't be inside each other.");
		}
		var l = Load();
		if (l.Any(f => Norm(f.Path).Equals(Norm(path), StringComparison.OrdinalIgnoreCase) && f.Kind == kind && (dest == null || Norm(f.Dest).Equals(Norm(dest), StringComparison.OrdinalIgnoreCase))))
			throw new Exception("That folder is already in the list.");
		l.Add(new UserFolder { Id = Guid.NewGuid().ToString("N").Substring(0, 8), Path = Path.GetFullPath(path), Kind = kind, Dest = dest == null ? null : Path.GetFullPath(dest) });
		Save(l);
	}

	public static void Forget(string id) { var l = Load(); l.RemoveAll(f => f.Id == id); Save(l); }

	public static UserFolder Get(string id)
	{
		var f = Load().FirstOrDefault(x => x.Id == id);
		if (f == null) throw new Exception("That folder isn't in the list any more.");
		return f;
	}

	/// <summary>The library an item id ("folder:relative path") belongs to.</summary>
	public static Library Of(string item)
	{
		return new Library(Get((item ?? "").Split(':')[0]));
	}

	public static Dictionary<string, object> State(string label)
	{
		var all = AeInstall.All();
		var ae = all.FirstOrDefault(a => a.Label == label) ?? all.FirstOrDefault();
		return new Dictionary<string, object>
		{
			{ "versions", all.Select(a => a.Label).ToArray() },
			{ "version", ae == null ? null : ae.Label },
			{ "folders", Load().Select(f => Row(f, ae)).ToArray() }
		};
	}

	private static Dictionary<string, object> Row(UserFolder f, AeInstall ae)
	{
		object items = new object[0];
		string error = null;
		try
		{
			if (!Directory.Exists(f.Path)) error = "This folder can't be reached right now";
			else items = new Library(f).Rows(ae);
		}
		catch (Exception e) { error = e.Message; }
		return new Dictionary<string, object>
		{
			{ "id", f.Id }, { "name", Path.GetFileName(f.Path.TrimEnd('\\')) == "" ? f.Path : Path.GetFileName(f.Path.TrimEnd('\\')) },
			{ "path", f.Path }, { "kind", f.Kind }, { "dest", f.Dest }, { "error", error }, { "items", items }
		};
	}
}

/// <summary>The normal Windows folder picker. WinForms on .NET Framework only has the old tree one.</summary>
internal static class FolderPicker
{
	public static string Show(IntPtr owner, string title)
	{
		var d = (IFileOpenDialog)new FileOpenDialog();
		try
		{
			uint o;
			d.GetOptions(out o);
			d.SetOptions(o | 0x20 | 0x40 | 0x800); // pick folders, real file system, must exist
			d.SetTitle(title);
			if (d.Show(owner) != 0) return null;
			IShellItem item;
			d.GetResult(out item);
			string path;
			item.GetDisplayName(0x80058000, out path);
			return path;
		}
		finally { Marshal.FinalReleaseComObject(d); }
	}

	[ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
	private class FileOpenDialog { }

	[ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IShellItem
	{
		void BindToHandler(IntPtr a, IntPtr b, IntPtr c, out IntPtr d);
		void GetParent(out IShellItem p);
		void GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name);
	}

	[ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IFileOpenDialog
	{
		[PreserveSig] int Show(IntPtr owner);
		void SetFileTypes(uint n, IntPtr t);
		void SetFileTypeIndex(uint i);
		void GetFileTypeIndex(out uint i);
		void Advise(IntPtr e, out uint c);
		void Unadvise(uint c);
		void SetOptions(uint o);
		void GetOptions(out uint o);
		void SetDefaultFolder(IShellItem i);
		void SetFolder(IShellItem i);
		void GetFolder(out IShellItem i);
		void GetCurrentSelection(out IShellItem i);
		void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string s);
		void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string s);
		void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string s);
		void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string s);
		void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string s);
		void GetResult(out IShellItem i);
	}
}
