namespace RobinHood70.Robby;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using RobinHood70.CommonCode;
using RobinHood70.Robby.Design;
using RobinHood70.WallE.Base;
using RobinHood70.WikiCommon;
using RobinHood70.WikiCommon.Parser;

// CONSIDER: Possibly extend to include a collection of results, indexed by a text key, so each module can be tracked separately and extending the entire Page object isn't required for new modules. This would allow extensions to co-exist (e.g., variables on a file page). The two potential issues I see are:
// * Boxing, which could be mitigated by having only extra data follow this scheme, while the basic page data uses the existing structure.
// * Key conflicts, which could be mitigated by namespacing (e.g., "WallE:File", "HoodBot:Variables").

/// <summary>Represents a wiki page.</summary>
/// <seealso cref="Title" />
public class Page : ITitle
{
	#region Static Fields
	private static readonly Dictionary<string, Func<object, (string Key, object Value)>> CustomHandlers = new(StringComparer.Ordinal);
	#endregion

	#region Fields
	private readonly Dictionary<Title, BacklinksTypes> backlinks = [];
	private readonly List<Category> categories = [];
	private readonly Dictionary<string, object> custom = new(StringComparer.Ordinal);
	private readonly List<Title> links = [];
	private readonly Dictionary<string, string> properties = new(StringComparer.Ordinal);
	private readonly List<Revision> revisions = [];
	private readonly List<Title> templates = [];
	private bool? isRedirect;
	private string text = string.Empty;
	#endregion

	#region Constructors

	/// <summary>Initializes a new instance of the <see cref="Page"/> class.</summary>
	/// <param name="title">The <see cref="Title"/> to copy values from.</param>
	/// <param name="options">The load options used for this page. Can be used to detect if default-valued information is legitimate or was never loaded.</param>
	/// <param name="apiItem">The API item to extract information from.</param>
	protected internal Page([NotNull, ValidatedNotNull] Title title, PageLoadOptions options, IApiTitle? apiItem)
	{
		// TODO: This should probably be re-written as some kind of inheritance thing, but I'm not quite sure how that would work and it's not the priority right now.
		this.LoadOptions = options;
		this.Title = title;
		switch (apiItem)
		{
			case null:
				break;
			case PurgeItem purgeItem:
				this.IsInvalid = purgeItem.Flags.HasAnyFlag(PurgeFlags.Invalid);
				this.IsMissing = purgeItem.Flags.HasAnyFlag(PurgeFlags.Missing);
				break;
			case WatchItem watchItem:
				this.IsInvalid = false;
				this.IsMissing = watchItem.Flags.HasAnyFlag(WatchFlags.Missing);
				break;
			case PageItem pageItem:
				this.IsInvalid = pageItem.Flags.HasAnyFlag(PageFlags.Invalid);
				this.IsMissing = pageItem.Flags.HasAnyFlag(PageFlags.Missing);
				this.PopulateRevisions(pageItem);
				this.PopulateInfo(pageItem);
				this.PreviouslyDeleted = this.IsMissing && pageItem.DeletedRevisions.Count > 0;
				this.PopulateLinks(pageItem);
				this.PopulateBacklinks(pageItem);
				this.PopulateProperties(pageItem);
				this.PopulateTemplates(pageItem);
				this.PopulateCategories(pageItem);
				if (pageItem.Custom?.Count > 0)
				{
					this.custom = new Dictionary<string, object>(StringComparer.Ordinal);
					foreach (var (key, value) in pageItem.Custom)
					{
						if (CustomHandlers.TryGetValue(key, out var handler))
						{
							var (customKey, customValue) = handler(value);
							this.custom[customKey] = customValue;
						}
						else
						{
							Debug.WriteLine("No handler for custom property: " + key);
							this.custom[key] = value;
						}
					}
				}

				this.IsLoaded = true;
				break;
			default:
				break;
		}
	}
	#endregion

	#region Public Properties

	/// <summary>Gets the backlinks on the page if they were requested in the last load operation.</summary>
	/// <value>The links used on the page.</value>
	/// <remarks>This includes links, transclusions, and file usage.</remarks>
	public IReadOnlyDictionary<Title, BacklinksTypes> Backlinks => this.backlinks;

	/// <summary>Gets or sets the canonical article path.</summary>
	/// <value>The canonical article path.</value>
	public Uri? CanonicalPath
	{
		get => field ?? this.Title.Site.GetArticlePath(this.Title.FullPageName());
		set;
	}

	/// <summary>Gets the page categories, if they were requested in the last load operation.</summary>
	/// <value>The categories the page is listed in.</value>
	public IReadOnlyList<Category> Categories => this.categories;

	/// <summary>Gets or sets the page language.</summary>
	/// <value>The page language, represented as a .NET CultureInfo object. If not available, returns <see cref="Site.Culture"/> instead.</value>
	/// <remarks>Setting this to <see langword="null"/> will force the Site value to be used.</remarks>
	public CultureInfo Culture
	{
		get => field ?? this.Site.Culture;
		set;
	}

	/// <summary>Gets the custom properties for the page.</summary>
	public IReadOnlyDictionary<string, object> Custom => this.custom;

	/// <summary>Gets the current revision.</summary>
	/// <value>The current revision.</value>
	/// <remarks>If revisions are loaded which do not include the current revision, this will be null.</remarks>
	public Revision? CurrentRevision
	{
		get => this.CurrentRevisionId == 0
			? null
			: field ??= ((List<Revision>)this.Revisions).Find(item => this.CurrentRevisionId > 0 && item.Id == this.CurrentRevisionId); private set;
	}

	/// <summary>Gets or sets the ID of the current revision.</summary>
	/// <value>The ID of the current revision.</value>
	/// <remarks>Even if this is populated, the current revision isn't guaranteed to be.</remarks>
	public long CurrentRevisionId { get; protected set; }

	/// <summary>Gets or sets the URI to edit the article in a browser.</summary>
	/// <value>The edit path.</value>
	public Uri? EditPath
	{
		get => field ?? (this.Title.Site.ScriptPath is null
			? null
			: new UriBuilder(this.Title.Site.ScriptPath)
			{
				Query = "title=" + Uri.EscapeDataString(this.Title.FullPageName()) + "&action=edit"
			}.Uri);
		set;
	}

	/// <summary>Gets a value indicating whether this <see cref="Page" /> exists.</summary>
	/// <value><see langword="true" /> if the page exists; otherwise, <see langword="false" />.</value>
	public bool Exists => !this.IsMissing && !this.IsInvalid;

	/// <summary>Gets a value indicating whether the page represents a disambiguation page.</summary>
	/// <returns><see langword="true" /> if this instance is disambiguation; otherwise, <see langword="false" />. On wikis where the Disambiguator extension isn't in use, this will fall back to a template-based approach. In that event, this can also return <see langword="null"/> if the <see cref="Templates"/> for the page aren't loaded or if there are no disambiguation templatesHash.</returns>
	public bool? IsDisambiguation
	{
		get
		{
			var site = this.Title.Site;

			// Disambiguator is 1.21+, so we don't need to worry about the fact that page properties are 1.17+.
			if (site.DisambiguatorAvailable && this.ModuleLoaded(PageModules.Properties))
			{
				return this.Properties.ContainsKey("disambiguation");
			}

			if (!this.ModuleLoaded(PageModules.Templates) ||
				site.DisambiguationTemplates.Count == 0)
			{
				return null;
			}

			HashSet<Title> templatesHash = [.. this.Templates];
			templatesHash.IntersectWith(site.DisambiguationTemplates);

			return templatesHash.Count > 0;
		}
	}

	/// <summary>Gets or sets a value indicating whether this <see cref="Page" /> is invalid.</summary>
	/// <value><see langword="true" /> if invalid; otherwise, <see langword="false" />.</value>
	public bool IsInvalid { get; protected set; }

	/// <summary>Gets or sets a value indicating whether this <see cref="Page" /> has been loaded.</summary>
	/// <value><see langword="true" /> if loaded; otherwise, <see langword="false" />.</value>
	public bool IsLoaded { get; protected set; }

	/// <summary>Gets or sets a value indicating whether this <see cref="Page" /> is missing.</summary>
	/// <value><see langword="true" /> if the page is missing; otherwise, <see langword="false" />.</value>
	public bool IsMissing { get; protected set; } = true;

	/// <summary>Gets or sets a value indicating whether this <see cref="Page" /> is new.</summary>
	/// <value><see langword="true" /> if the page is new; otherwise, <see langword="false" />.</value>
	public bool IsNew { get; protected set; }

	/// <summary>Gets a value indicating whether this <see cref="Page" /> is a redirect.</summary>
	/// <value><see langword="true" /> if the page is a redirect; otherwise, <see langword="false" />.</value>
	public bool IsRedirect
	{
		get
		{
			this.isRedirect ??= this.Site.GetRedirectLink(this.Text) is not null;
			return this.isRedirect.Value;
		}
	}

	/// <summary>Gets the links on the page, if they were requested in the last load operation.</summary>
	/// <value>The links used on the page.</value>
	public IReadOnlyList<Title> Links => this.links;

	/// <summary>Gets the information that was loaded for this page.</summary>
	/// <value>The load options.</value>
	public PageLoadOptions LoadOptions { get; } = PageLoadOptions.None;

	/// <summary>Gets or sets a value indicating whether this <see cref="Page"/> has previously been deleted.</summary>
	/// <value><see langword="true"/> if the page has previously been deleted; otherwise, <see langword="false"/>.</value>
	public bool PreviouslyDeleted { get; protected set; }

	/// <summary>Gets the page properties, if they were requested in the last load operation.</summary>
	/// <value>The list of page properties.</value>
	public IReadOnlyDictionary<string, string> Properties => this.properties;

	/// <summary>Gets the protection entries for the page.</summary>
	/// <value>The protection entries.</value>
	public IReadOnlyDictionary<string, ProtectionEntry> Protections { get; } = new Dictionary<string, ProtectionEntry>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets the page revisions, if they were requested in the last load operation.</summary>
	/// <value>The revisions list.</value>
	public IReadOnlyList<Revision> Revisions => this.revisions;

	/// <summary>Gets or sets the timestamp when the page was loaded. Used for edit conflict detection.</summary>
	/// <value>The start timestamp.</value>
	public DateTime? StartTimestamp { get; protected set; }

	/// <summary>Gets the templatesHash used on the page, if they were requested in the last load operation.</summary>
	/// <value>The templatesHash used on the page.</value>
	public IReadOnlyList<Title> Templates => this.templates;

	/// <summary>Gets or sets the text, if revisions were requested in the last load operation.</summary>
	/// <value>The page text.</value>
	[AllowNull]
	public string Text
	{
		// Do not convert this to a field-backed property or it can cause isRedirect to be ignored.
		get => this.text;
		set
		{
			this.text = value ?? string.Empty;
			this.isRedirect = null;
		}
	}

	/// <summary>Gets a value indicating whether the <see cref="Text" /> property has been modified.</summary>
	/// <value><see langword="true" /> if the text no longer matches the first revision; otherwise, <see langword="false" />.</value>
	/// <remarks>This is currently simply a shortcut property to compare the Text with Revisions[0]. This may not be an accurate reflection of modification status when loading a specific revision range or in other unusual circumstances.</remarks>
	public bool TextModified => !this.Text.TrimEnd().OrdinalEquals(this.CurrentRevision?.Text ?? string.Empty);

	/// <summary>Gets the site to which this Page belongs.</summary>
	/// <value>The site.</value>
	public Site Site => this.Title.Site; // Temporary

	/// <summary>Gets the page title.</summary>
	public Title Title { get; }
	#endregion

	#region Public Static Methods

	/// <summary>Creates a new page from a <see cref="Title"/> object.</summary>
	/// <param name="title">The title to use.</param>
	/// <returns>A new page based on the title.</returns>
	public static Page FromTitle(Title title)
	{
		ArgumentNullException.ThrowIfNull(title);
		return title.Site.CreatePage(title);
	}

	/// <summary>Creates a new page from a <see cref="Title"/> object, filled with the supplied text.</summary>
	/// <param name="title">The title to use.</param>
	/// <param name="text">The text of the page.</param>
	/// <returns>A new page based on the title.</returns>
	public static Page FromTitle(Title title, string text)
	{
		ArgumentNullException.ThrowIfNull(title);
		return title.Site.CreatePage(title, text);
	}

	/// <summary>Registers a handler to transform a custom object to the desired form for a Page object.</summary>
	/// <param name="key">The key for the custom property.</param>
	/// <param name="handler">The handler to register.</param>
	/// <exception cref="ArgumentException">Thrown if a handler for the specified key already exists.</exception>
	public static void RegisterCustomPropertyHandler(string key, Func<object, (string Key, object Value)> handler)
	{
		ArgumentNullException.ThrowIfNull(key);
		ArgumentNullException.ThrowIfNull(handler);
		CustomHandlers.TryAdd(key, handler);
	}
	#endregion

	#region Public Methods

	/// <summary>Gets the redirect target from the page text.</summary>
	/// <returns>A <see cref="LinkNode"/> object with the raw redirect or <see langword="null"/>.</returns>
	public LinkNode? GetRedirectLink() => this.Site.GetRedirectLink(this.Text);

	/// <summary>Gets the redirect target from the page text.</summary>
	/// <returns>A <see cref="FullTitle"/> object with the parsed redirect or <see langword="null"/>.</returns>
	public FullTitle? GetRedirectTarget() => this.Site.GetRedirectFromText(this.Text);

	/// <summary>Gets the revision that comes immediately before the oldest revision currently in <see cref="Revisions"/>.</summary>
	/// <remarks>If no revisions are currently loaded or no older revisions exist on the wiki, this method will fail silently. Check the count of revisions before and after to determine success.</remarks>
	public void LoadPreviousRevision()
	{
		if (this.revisions.Count > 0)
		{
			var tempPages = PageCollection.Unlimited(this.Site, this.LoadOptions);
			var previous = this.Revisions[^1].ParentId;
			tempPages.GetRevisionIds([previous]);
			if (tempPages.Count == 1 &&
				tempPages[0] is Page tempPage &&
				tempPage.Revisions.Count == 1)
			{
				this.revisions.Add(tempPage.Revisions[0]);
			}
		}
	}

	/// <summary>Convenience method to determine if the page has a specific module loaded.</summary>
	/// <param name="module">The module to check.</param>
	/// <returns><see langword="true"/> if LoadOptions.Modules includes the specified module; otherwise, <see langword="false"/>.</returns>
	public bool ModuleLoaded(PageModules module) => this.LoadOptions.Modules.HasAnyFlag(module);

	/// <summary>Convenience function to get a specific protection level as a string.</summary>
	/// <param name="protectionType">The protection type to search for.</param>
	/// <returns>The protection level, or <see langword="null"/> if the page has no protection for that type.</returns>
	public string? ProtectionLevel(string protectionType) => this.Protections.TryGetValue(protectionType, out var protection)
		? protection.Level
		: null;

	/// <summary>Saves the page.</summary>
	/// <param name="editSummary">The edit summary.</param>
	/// <param name="isMinor">Whether the edit should be marked as minor.</param>
	/// <returns>A value indicating the change status of the edit.</returns>
	public ChangeStatus Save([Localizable(true)] string editSummary, bool isMinor) => this.Save(editSummary, isMinor, Tristate.Unknown, false, true);

	/// <summary>Saves the page with full options.</summary>
	/// <param name="editSummary">The edit summary.</param>
	/// <param name="isMinor">Whether the edit should be marked as minor.</param>
	/// <param name="createOnly">Whether the edit should only occur if it would create a new page (<see cref="Tristate.True"/>), if it would not create a new page (<see cref="Tristate.False"/>) or it doesn't matter (<see cref="Tristate.Unknown"/>).</param>
	/// <param name="recreateIfJustDeleted">Whether to recreate the page if it was deleted since being loaded.</param>
	/// <returns>A value indicating the change status of the edit.</returns>
	public ChangeStatus Save([Localizable(true)] string editSummary, bool isMinor, Tristate createOnly, bool recreateIfJustDeleted) => this.Save(editSummary, isMinor, createOnly, recreateIfJustDeleted, true);

	/// <summary>Saves the page with full options.</summary>
	/// <param name="editSummary">The edit summary.</param>
	/// <param name="isMinor">Whether the edit should be marked as minor.</param>
	/// <param name="createOnly">Whether the edit should only occur if it would create a new page (<see cref="Tristate.True"/>), if it would not create a new page (<see cref="Tristate.False"/>) or it doesn't matter (<see cref="Tristate.Unknown"/>).</param>
	/// <param name="recreateIfJustDeleted">Whether to recreate the page if it was deleted since being loaded.</param>
	/// <param name="isBotEdit">Whether the edit should be marked as a bot edit.</param>
	/// <returns>A value indicating the change status of the edit.</returns>
	public ChangeStatus Save([Localizable(true)] string editSummary, bool isMinor, Tristate createOnly, bool recreateIfJustDeleted, bool isBotEdit)
	{
		if (!this.TextModified)
		{
			return ChangeStatus.NoEffect;
		}

		PageTextChangeArgs changeArgs = new(this, nameof(this.Save), editSummary, isMinor, isBotEdit, recreateIfJustDeleted);

		return this.Site.PublishPageTextChange(changeArgs, ChangeFunc);

		ChangeStatus ChangeFunc()
		{
			// Modification status re-checked here because a subscriber may have reverted the page during PublishPageTextChange.
			if (!this.TextModified)
			{
				return ChangeStatus.NoEffect;
			}

			EditInput input = new(this.Title.FullPageName(), this.Text)
			{
				BaseTimestamp = this.CurrentRevision?.Timestamp,
				StartTimestamp = this.StartTimestamp,
				Bot = changeArgs.BotEdit,
				Minor = changeArgs.Minor ? Tristate.True : Tristate.False,
				Recreate = changeArgs.RecreateIfJustDeleted,
				Summary = changeArgs.EditSummary,
				RequireNewPage = createOnly,
			};

			var retval = this.Site.AbstractionLayer.Edit(input);
			return retval.Flags.HasAnyFlag(EditFlags.NoChange)
				? ChangeStatus.NoEffect
				: retval.Result.OrdinalEquals("Success")
					? ChangeStatus.Success
					: ChangeStatus.Failure;
		}
	}

	/// <summary>Saves the page text under a new name, overwriting any previous text.</summary>
	/// <param name="saveName">The name to save the page as.</param>
	/// <param name="editSummary">The edit summary.</param>
	/// <param name="isMinor">Whether the edit should be marked as minor.</param>
	/// <param name="createOnly">Whether the edit should only occur if it would create a new page (<see cref="Tristate.True"/>), if it would not create a new page (<see cref="Tristate.False"/>) or it doesn't matter (<see cref="Tristate.Unknown"/>).</param>
	/// <param name="recreateIfJustDeleted">Whether to recreate the page if it was deleted since being loaded.</param>
	/// <param name="isBotEdit">Whether the edit should be marked as a bot edit.</param>
	/// <returns>A value indicating the change status of the edit.</returns>
	public ChangeStatus SaveAs(string saveName, [Localizable(true)] string editSummary, bool isMinor, Tristate createOnly, bool recreateIfJustDeleted, bool isBotEdit)
	{
		PageTextChangeArgs changeArgs = new(this, nameof(this.SaveAs), editSummary, isMinor, isBotEdit, recreateIfJustDeleted);
		return this.Site.PublishPageTextChange(changeArgs, ChangeFunc);

		ChangeStatus ChangeFunc()
		{
			EditInput input = new(saveName, this.Text)
			{
				Bot = changeArgs.BotEdit,
				Minor = changeArgs.Minor ? Tristate.True : Tristate.False,
				Recreate = changeArgs.RecreateIfJustDeleted,
				Summary = changeArgs.EditSummary,
				RequireNewPage = createOnly,
			};

			var retval = this.Site.AbstractionLayer.Edit(input);
			return retval.Flags.HasAnyFlag(EditFlags.NoChange)
				? ChangeStatus.NoEffect
				: retval.Result.OrdinalEquals("Success")
					? ChangeStatus.Success
					: ChangeStatus.Failure;
		}
	}

	/// <summary>Sets <see cref="StartTimestamp"/> to 2000-01-01. This allows the Save function to detect if a page has ever been deleted.</summary>
	public void SetMinimalStartTimestamp() => this.StartTimestamp = new DateTime(2000, 1, 1);
	#endregion

	#region Public Override Methods

	/// <inheritdoc/>
	public override string ToString() => this.Title.FullPageName();
	#endregion

	#region Protected Virtual Methods

	/// <summary>When overridden in a derived class, allows custom property inputs to be specified as necessary.</summary>
	protected virtual void BuildCustomPropertyInputs()
	{
	}
	#endregion

	#region Private Methods
	private void PopulateBacklinks(PageItem pageItem)
	{
		this.backlinks.Clear();
		this.PopulateBacklinksType(pageItem.FileUsages, BacklinksTypes.ImageUsage);
		this.PopulateBacklinksType(pageItem.LinksHere, BacklinksTypes.Backlinks);
		this.PopulateBacklinksType(pageItem.TranscludedIn, BacklinksTypes.EmbeddedIn);
	}

	private void PopulateBacklinksType(IEnumerable<IApiTitleOptional> list, BacklinksTypes type)
	{
		foreach (var link in list)
		{
			Globals.ThrowIfNull(link.Title, nameof(link), nameof(link.Title));
			Title title = TitleFactory.FromUnvalidated(this.Title.Site, link.Title);
			if (this.backlinks.ContainsKey(title))
			{
				this.backlinks[title] |= type;
			}
			else
			{
				this.backlinks[title] = type;
			}
		}
	}

	private void PopulateCategories(PageItem pageItem)
	{
		this.categories.Clear();
		foreach (var category in pageItem.Categories)
		{
			var factory = TitleFactory.CoValidate(this.Site, category.Namespace, category.Title);
			this.categories.Add(new Category(factory, category.SortKey, category.Hidden));
		}
	}

	private void PopulateInfo(PageItem pageItem)
	{
		var protections = (Dictionary<string, ProtectionEntry>)this.Protections;
		if (pageItem.Info is PageInfo info)
		{
			this.CanonicalPath = info.CanonicalUrl;
			this.Culture = Globals.GetCulture(info.Language);
			this.CurrentRevisionId = info.LastRevisionId;
			this.EditPath = info.EditUrl;
			this.IsNew = info.Flags.HasAnyFlag(PageInfoFlags.New);
			this.isRedirect = info.Flags.HasAnyFlag(PageInfoFlags.Redirect);
			this.StartTimestamp = pageItem.Info.StartTimestamp ?? this.Site.AbstractionLayer.CurrentTimestamp;
			this.text = this.CurrentRevisionId == 0 ? string.Empty : this.CurrentRevision?.Text ?? string.Empty;
			foreach (var protItem in pageItem.Info.Protections)
			{
				protections.Add(protItem.Type, new ProtectionEntry(protItem));
			}
		}
		else
		{
			this.CanonicalPath = null;
			this.CurrentRevisionId = 0;
			this.EditPath = null;
			this.IsNew = false;
			this.isRedirect = false;
			protections.Clear();
			this.StartTimestamp = this.Site.AbstractionLayer.CurrentTimestamp;
			this.text = string.Empty;
		}
	}

	private void PopulateLinks(PageItem pageItem)
	{
		this.links.Clear();
		foreach (var link in pageItem.Links)
		{
			this.links.Add(TitleFactory.FromUnvalidated(this.Site, link.Title));
		}
	}

	private void PopulateProperties(PageItem pageItem)
	{
		this.properties.Clear();
		foreach (var property in pageItem.Properties)
		{
			this.properties[property.Name] = property.Value;
		}
	}

	private void PopulateRevisions(PageItem pageItem)
	{
		this.revisions.Clear();
		this.CurrentRevision = null;
		foreach (var rev in pageItem.Revisions)
		{
			this.revisions.Add(new Revision(rev));
		}
	}

	private void PopulateTemplates(PageItem pageItem)
	{
		this.templates.Clear();
		foreach (var link in pageItem.Templates)
		{
			this.templates.Add(TitleFactory.FromUnvalidated(this.Site, link.Title));
		}
	}
	#endregion
}