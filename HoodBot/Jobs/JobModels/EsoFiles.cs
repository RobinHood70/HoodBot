namespace RobinHood70.HoodBot.Jobs.JobModels;

using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using RobinHood70.CommonCode;
using RobinHood70.HoodBot.Uesp;
using RobinHood70.Robby;
using RobinHood70.Robby.Design;
using RobinHood70.WikiCommon;

#region Public Enumerations
internal enum EsoFileTypes
{
	Books,
	Collectibles,
	CrownCrates,
	GameUIArt,
	Icons,
	Lang,
	LoadScreens,
	Maps,
	Quests,
	SplitIcons,
	Store,
	TreasureMaps,
	TreeIcons,
	Tribute,
	Tutorial,
}
#endregion

internal static class EsoFiles
{
	#region Private Constants
	private const string FileVersionsName = "FileVersions.csv";
	#endregion

	#region Static Fields
	private static readonly string EsoUIArtFolder = Path.Combine(LocalConfig.BotDataFolder, "esoui", "art");
	#endregion

	#region Public Properties
	public static IReadOnlyDictionary<EsoFileTypes, string> FileSystemNames { get; } = new Dictionary<EsoFileTypes, string>
	{
		[EsoFileTypes.Books] = "books",
		[EsoFileTypes.Collectibles] = "collectibles",
		[EsoFileTypes.CrownCrates] = "crowncrates",
		[EsoFileTypes.GameUIArt] = "gameuiart",
		[EsoFileTypes.Icons] = "icons",
		[EsoFileTypes.Lang] = "lang",
		[EsoFileTypes.LoadScreens] = "loadscreens",
		[EsoFileTypes.Maps] = "maps",
		[EsoFileTypes.Quests] = "quests",
		[EsoFileTypes.SplitIcons] = "spliticons",
		[EsoFileTypes.Store] = "store",
		[EsoFileTypes.TreasureMaps] = "treasuremaps",
		[EsoFileTypes.TreeIcons] = "treeicons",
		[EsoFileTypes.Tribute] = "tribute",
		[EsoFileTypes.Tutorial] = "tutorial",
	};
	#endregion

	#region Public Methods
	public static string CalculateHash(string fileName)
	{
		using var stream = new FileStream(
				fileName,
				FileMode.Open,
				FileAccess.Read,
				FileShare.Read,
				bufferSize: 65536,
				FileOptions.SequentialScan);
		return Globals.GetHash(stream, HashAlgorithmName.SHA1);
	}

	public static IReadOnlyDictionary<string, IReadOnlyCollection<string>> CalculateHashes(EsoFileTypes fileType)
	{
		var directory = LocalPath(fileType);
		if (!Directory.Exists(directory))
		{
			throw new DirectoryNotFoundException("Directory not found: " + directory);
		}

		var searchPattern = fileType switch
		{
			EsoFileTypes.Books or EsoFileTypes.Quests => "*.txt",
			EsoFileTypes.Lang => "*.*",
			EsoFileTypes.Maps => "*.jpg",
			EsoFileTypes.Collectibles or EsoFileTypes.CrownCrates or EsoFileTypes.GameUIArt
				or EsoFileTypes.Icons or EsoFileTypes.LoadScreens or EsoFileTypes.SplitIcons
				or EsoFileTypes.Store or EsoFileTypes.TreasureMaps or EsoFileTypes.TreeIcons
				or EsoFileTypes.Tribute or EsoFileTypes.Tutorial => "*.png",
			_ => throw new ArgumentOutOfRangeException(nameof(fileType), fileType, null),
		};

		return CalculateHashes(directory, searchPattern);
	}

	public static IReadOnlyDictionary<string, IReadOnlyCollection<string>> CalculateHashes(string directory, string searchPattern)
	{
		var retval = new ConcurrentDictionary<string, List<string>>(StringComparer.Ordinal);
		var offset = EsoUIArtFolder.Length + 1;

		Parallel.ForEach(
			source: Directory.EnumerateFiles(directory, searchPattern, SearchOption.AllDirectories),
			localInit: static () => ArrayPool<byte>.Shared.Rent(65536),
			body: (file, _, buffer) =>
			{
				var checksum = CalculateHash(file);
				var formattedName = FormatIconPath(file.AsSpan(offset));
				var set = retval.GetOrAdd(checksum, static _ => new List<string>(1));
				lock (set)
				{
					set.Add(formattedName);
				}

				return buffer;
			},
			localFinally: static buffer => ArrayPool<byte>.Shared.Return(buffer));

		return retval.ToDictionary(
			static kvp => kvp.Key,
			static kvp => (IReadOnlyCollection<string>)kvp.Value,
			StringComparer.Ordinal);
	}

	public static string? DownloadEsoFile(this WikiJob job, EsoFileTypes fileType)
	{
		var version = EsoLog.LatestDBUpdate(string.Empty);
		return DownloadEsoFile(job, fileType, version);
	}

	public static string? DownloadEsoFile(this WikiJob job, EsoFileTypes fileType, EsoVersion desiredVersion)
	{
		ArgumentNullException.ThrowIfNull(job);
		var fileVersions = GetFileVersions();
		var extractPath = LocalPath(fileType);
		if (fileVersions[FileSystemNames[fileType]] == desiredVersion)
		{
			return extractPath;
		}

		var zipFile = LocalFileName(fileType);
		var zipName = Path.GetFileName(zipFile);
		var remotePath = RemoteFileName(desiredVersion, fileType);
		job.StatusWriteLine($"Downloading {remotePath}");
		if (!job.Site.Download(remotePath, zipFile))
		{
			return null;
		}

		job.StatusWriteLine($"Extracting {zipName}");
		if (Directory.Exists(extractPath))
		{
			Directory.Delete(extractPath, true);
		}

		ZipFile.ExtractToDirectory(zipFile, extractPath, false);
		fileVersions[FileSystemNames[fileType]] = desiredVersion;
		SaveFileVersions(fileVersions);

		return extractPath;
	}

	public static IDictionary<string, EsoVersion> GetFileVersions()
	{
		var retval = new SortedDictionary<string, EsoVersion>(StringComparer.Ordinal);
		var fullPath = Path.Combine(EsoUIArtFolder, FileVersionsName);
		if (File.Exists(fullPath))
		{
			var options = new CsvOptions { HasHeaderRow = false };
			var csv = new CsvFile(fullPath, options);
			foreach (var row in csv.ReadRows())
			{
				var name = row[0];
				var version = row[1];
				retval.Add(name, new EsoVersion(version));
			}
		}

		foreach (var fileName in FileSystemNames.Values)
		{
			retval.TryAdd(fileName, EsoVersion.Empty);
		}

		return retval;
	}

	public static ReadOnlyDictionary<string, Title> GetOriginalFiles(UespSite site)
	{
		ArgumentNullException.ThrowIfNull(site);
		var retval = new Dictionary<string, Title>(StringComparer.OrdinalIgnoreCase);
		var pages = site.GetMetaVariables(PageModules.Info | PageModules.FileInfo, false, "originalfile");
		pages.SetLimitations(LimitationType.OnlyAllow, MediaWikiNamespaces.File);
		pages.GetCustomGenerator(new VariablesInput() { Variables = ["originalfile"] });
		foreach (var page in pages)
		{
			var variables = (VariablesPageModule)page.Custom[VariablesPageModule.PropertyName];
			if (variables.GetVariable("originalfile") is not string originalFileName)
			{
				Debug.WriteLine("Missing originalfileName parameter: " + page.Title.FullPageName()); // Possible, but undesirable.
				continue;
			}

			var fileInfo = (FilePageModule)page.Custom[FilePageModule.PropertyName];
			if (!retval.TryAdd(originalFileName, page.Title))
			{
				// Always use earliest page in the event of a conflict. While this could lead to repeatedly sorting the same set of file revisions, the number of conflicts and the number of file revisions are both likely to be small.
				var firstPage = retval[originalFileName];
				var fileModule = (FilePageModule)pages[firstPage].Custom[FilePageModule.PropertyName];
				var firstDate = fileModule.FileRevisions.OrderBy(fr => fr.Timestamp).FirstOrDefault()?.Timestamp;
				var currentDate = fileInfo.FileRevisions.OrderBy(fr => fr.Timestamp).FirstOrDefault()?.Timestamp;
				if (currentDate < firstDate)
				{
					retval[originalFileName] = page.Title;
				}
			}
		}

		pages.Clear();
		return retval.AsReadOnly();
	}

	public static string LocalFileName(EsoFileTypes fileType) => LocalPath(fileType) + ".zip";

	public static string LocalPath(EsoFileTypes fileType) => Path.Combine(EsoUIArtFolder, FileSystemNames[fileType]);

	public static string RemoteFileName(EsoVersion patchVersion, EsoFileTypes fileType) =>
		$"{RemotePath(patchVersion)}{FileSystemNames[fileType]}.zip";

	public static string RemotePath(EsoVersion patchVersion) => $"https://esofiles.uesp.net/update-{patchVersion}/";

	public static string SanitizeFileName(string fileName)
	{
		fileName = fileName.Replace("<br>", string.Empty, StringComparison.OrdinalIgnoreCase);
		if (fileName.Length > 0 && fileName[0] == '/')
		{
			fileName = fileName[1..];
		}

		if (fileName.StartsWith("esoui/art/", StringComparison.OrdinalIgnoreCase))
		{
			fileName = fileName[10..];
		}

		var split = fileName.Split('.', 2);
		var ext = split.Length > 1 ? split[1] : string.Empty;
		if (string.Equals(ext, "png", StringComparison.OrdinalIgnoreCase) ||
			string.Equals(ext, "dds", StringComparison.OrdinalIgnoreCase) ||
			string.Equals(ext, "jpg", StringComparison.OrdinalIgnoreCase))
		{
			fileName = split[0];
		}

		return fileName;
	}

	public static void SaveFileVersions(IDictionary<string, EsoVersion> versions)
	{
		ArgumentNullException.ThrowIfNull(versions);
		var fullPath = Path.Combine(EsoUIArtFolder, FileVersionsName);
		var csv = new CsvFile(fullPath);
		foreach (var fileName in FileSystemNames)
		{
			versions.TryAdd(fileName.Value, EsoVersion.Empty);
		}

		foreach (var row in versions)
		{
			var value = row.Value.ToString();
			if (value.Length > 0)
			{
				csv.Add(row.Key, row.Value.ToString());
			}
		}

		csv.Save();
	}
	#endregion

	#region Private Methods
	private static void CopyAndNormalizeSeparators(Span<char> span, ReadOnlySpan<char> src)
	{
		src.CopyTo(span);
		if (Path.DirectorySeparatorChar != '/')
		{
			span.Replace(Path.DirectorySeparatorChar, '/');
		}
	}

	private static string FormatIconPath(ReadOnlySpan<char> relativePath)
	{
		var lastDot = relativePath.LastIndexOf('.');
		if (lastDot != -1)
		{
			relativePath = relativePath[..lastDot];
		}

		return string.Create(relativePath.Length, relativePath, CopyAndNormalizeSeparators);
	}
	#endregion
}