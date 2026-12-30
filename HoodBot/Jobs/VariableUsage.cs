namespace RobinHood70.HoodBot.Jobs;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using RobinHood70.CommonCode;
using RobinHood70.HoodBot.Jobs.JobModels;
using RobinHood70.Robby;
using RobinHood70.Robby.Design;
using RobinHood70.Robby.Parser;
using RobinHood70.WikiCommon;
using RobinHood70.WikiCommon.Parser;

[method: JobInfo("Variable Usage")]
internal sealed class VariableUsage(JobManager jobManager) : WikiJob(jobManager, JobType.ReadOnly)
{
	#region Static Fields
	private static readonly Dictionary<string, Keyword> TextToKeyword = new(StringComparer.OrdinalIgnoreCase)
	{
		// These will almost certainly always have a hash in front of them, but by not stripping it in advance, we allow for future keywords not to if needed.
		["#inherit"] = Keyword.Inherit,
		["#load"] = Keyword.Load,
		["#return"] = Keyword.Return,
		["#save"] = Keyword.Save,
	};
	#endregion

	#region Fields
	private readonly Dictionary<Keyword, List<ParserFunction>> allCalls = new();
	#endregion

	#region Private Enum
	private enum Keyword
	{
		Inherit,
		Load,
		Return,
		Save
	}
	#endregion

	#region Protected Override Methods
	protected override void Main()
	{
		this.StatusWriteLine("Loading pages");
		this.ResetProgress(2);
		var results = PageCollection.Unlimited(this.Site);
		results.GetNamespace(MediaWikiNamespaces.Template);
		this.Progress++;
		this.StatusWriteLine("Exporting");
		this.GetCalls(results);
		this.ExportResults();
		this.Progress++;
	}
	#endregion

	#region Private Static Methods
	private static List<string> BuildHeader(Keyword keyword, int maxCount)
	{
		List<string> header = new(maxCount + 3)
		{
			"Template Name"
		};

		if (keyword == Keyword.Load)
		{
			header.Add("Load Page");
		}

		if (keyword is Keyword.Load or Keyword.Save)
		{
			header.Add("Set");
		}

		for (var i = 1; i <= maxCount; i++)
		{
			header.Add($"Variable {i}");
		}

		return header;
	}

	private static string GetKeywordText(Keyword keyword) => keyword switch
	{
		Keyword.Inherit => "#inherit",
		Keyword.Load => "#load",
		Keyword.Return => "#return",
		Keyword.Save => "#save",
		_ => throw new ArgumentOutOfRangeException(nameof(keyword))
	};
	#endregion

	#region Private Methods
	private void ExportResults()
	{
		try
		{
			foreach (var callList in this.allCalls)
			{
				this.WriteFile(callList.Key, callList.Value);
			}

			this.StatusWriteLine("Files saved to bot folder.");
		}
		catch (IOException e)
		{
			this.StatusWriteLine("Couldn't save files to bot folder.");
			this.StatusWriteLine(e.Message);
		}
	}

	private void GetCalls(PageCollection pages)
	{
		foreach (var page in pages)
		{
			var parser = new SiteParser(page);
			foreach (var template in parser.TemplateNodes)
			{
				var templateTitle = template.GetTitleText(true);
				var index = templateTitle.IndexOf(':');
				var name = index == -1 ? templateTitle : templateTitle[..index];

				// Names ending in spaces are invalid in MediaWiki, so no need to trim before matching.
				if (!TextToKeyword.TryGetValue(name, out var keyword))
				{
					continue;
				}

				var function = new ParserFunction(page.Title);
				if (index != -1 && index < templateTitle.Length - 1)
				{
					// Skipped if colon comes last (e.g. {{#inherit:|a|b|c}})
					function.Variables.Add(templateTitle[(index + 1)..].TrimStart());
				}

				function.ParseTemplateParameters(template);
				if (!this.allCalls.TryGetValue(keyword, out var list))
				{
					list = new List<ParserFunction>();
					this.allCalls.Add(keyword, list);
				}

				list.Add(function);
			}
		}

		foreach (var list in this.allCalls.Values)
		{
			list.Sort(TitleComparer.Instance);
		}
	}

	private void WriteFile(Keyword keyword, List<ParserFunction> list)
	{
		var maxCount = list.Max(k => k.Variables.Count);
		if (keyword == Keyword.Load && maxCount > 0)
		{
			// Variables[0] for #load is the page name, so ignore that in the total.
			maxCount--;
		}

		var keywordText = GetKeywordText(keyword);
		var fileName = LocalConfig.BotDataSubPath(keywordText.TrimStart('#').UpperFirst() + " Variables.txt");
		var csvFile = new CsvFile(fileName);
		csvFile.AddHeader(BuildHeader(keyword, maxCount));

		foreach (var call in list)
		{
			List<string> cells = new(call.Variables.Count + 3)
			{
				call.Title.PageName
			};

			// If Variables.Count == 0, the call is malformed, but don't let that stop us.
			if (keyword == Keyword.Load)
			{
				cells.Add(call.Variables.Count == 0
					? string.Empty
					: call.Variables[0]);
			}

			if (keyword is Keyword.Load or Keyword.Save)
			{
				cells.Add(call.Set);
			}

			if (call.Variables.Count > 0)
			{
				if (keyword == Keyword.Load)
				{
					cells.AddRange(CollectionsMarshal.AsSpan(call.Variables)[1..]);
				}
				else
				{
					cells.AddRange(call.Variables);
				}
			}

			csvFile.Add(cells);
		}

		this.StatusWriteLine($"{keywordText}: {csvFile.Count} rows");
		csvFile.Save();
	}
	#endregion

	#region Private Classes
	private sealed class ParserFunction : ITitle
	{
		#region Constructors
		internal ParserFunction(Title title)
		{
			this.Title = title;
		}
		#endregion

		#region Public Properties
		public string Set { get; private set; } = string.Empty;

		public Title Title { get; }

		public List<string> Variables { get; } = new List<string>();
		#endregion

		#region Public Methods
		public void ParseTemplateParameters(TemplateNode template)
		{
			foreach (var param in template.Parameters)
			{
				switch (param.GetNameText()?.ToLowerInvariant())
				{
					case null:
						var value = param.GetValueText(true).Trim();
						if (value.Length > 0)
						{
							// Empty values can be ignored in all cases.
							this.Variables.Add(value);
						}

						break;
					case "set":
					case "subset":
						this.Set = param.GetValueText(true).Trim();
						break;
					case "case":
					case "exists":
					case "if":
					case "ifnot":
						break;
					default:
						var fullParam = param.ToKeyValue();
						if (fullParam.Length > 0)
						{
							this.Variables.Add(fullParam);
						}

						break;
				}
			}
		}
		#endregion
	}
	#endregion
}