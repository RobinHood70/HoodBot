namespace RobinHood70.WikiCommon.Parser;

// TODO: This class still needs some work to make sure it's consistent and has all reasonably useful methods (and possibly removing any cruft).
// TODO: Make this observable in some fashion. Might mean using an embedded list rather than inheriting from List<T> directly.
// TODO: Make this fluent.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.RegularExpressions;
using RobinHood70.CommonCode;

#region Public Delegates

/// <summary>  A delegate for the method required by the Replace method.</summary>
/// <param name="node">The node.</param>
public delegate IList<IWikiNode>? NodeReplacer(IWikiNode node);
#endregion

#region Public Enumerations

/// <summary>Locations to replace text in.</summary>
[Flags]
public enum ReplaceLocations
{
	// CONSIDER: This needs more thought about how to handle inner replacements. Currently, Text is assumed for all inner replacements. Could be new flags instead or a new parameter.
	// CONSIDER: Include an overload to specify the method to use for custom replacement? But is that really any better than just doing the whole thing yourself?
	// CONSIDER: Handle tags? Seems really messy.

	/// <summary>Go through the motions of replacing without doing anything.</summary>
	None = 0,

	/// <summary>Replace text in comments.</summary>
	Comments = 1,

	/// <summary>Replace text in headers.</summary>
	Headers = 1 << 1,

	/// <summary>Replace text in link parameter values.</summary>
	LinkValues = 1 << 2,

	/// <summary>Replace text in template parameter values.</summary>
	ParameterValues = 1 << 3,

	/// <summary>Replace text in text.</summary>
	Text = 1 << 4,

	/// <summary>Replace everywhere.</summary>
	All = Comments | Headers | LinkValues | ParameterValues | Text
}
#endregion

/// <summary>A collection of <see cref="IWikiNode"/>s representing wiki text. Implemented as a linked list.</summary>
public class WikiNodeCollection : List<IWikiNode>
{
	#region Constructors

	/// <summary>Initializes a new instance of the <see cref="WikiNodeCollection"/> class.</summary>
	/// <param name="factory">The factory to use to create new nodes.</param>
	public WikiNodeCollection(IWikiNodeFactory factory)
	{
		ArgumentNullException.ThrowIfNull(factory);
		this.Factory = factory;
	}

	/// <summary>Initializes a new instance of the <see cref="WikiNodeCollection"/> class.</summary>
	/// <param name="factory">The factory to use to create new nodes.</param>
	/// <param name="nodes">The nodes to initialize the collection with.</param>
	public WikiNodeCollection(IWikiNodeFactory factory, params IWikiNode[] nodes)
		: this(factory, (IEnumerable<IWikiNode>)nodes)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WikiNodeCollection"/> class.</summary>
	/// <param name="factory">The factory to use to create new nodes.</param>
	/// <param name="nodes">The nodes to initialize the collection with.</param>
	public WikiNodeCollection(IWikiNodeFactory factory, IEnumerable<IWikiNode> nodes)
		: base(nodes)
	{
		ArgumentNullException.ThrowIfNull(factory);
		this.Factory = factory;
	}
	#endregion

	#region Public Properties

	/// <summary>Gets the <see cref="IWikiNodeFactory"/> used to create new nodes.</summary>
	/// <value>The factory.</value>
	public IWikiNodeFactory Factory { get; }

	/// <summary>Gets the <see cref="HeaderNode"/>s on the page.</summary>
	/// <value>The header nodes.</value>
	public IEnumerable<HeaderNode> HeaderNodes => this.FindAll<HeaderNode>();

	/// <summary>Gets the <see cref="LinkNode"/>s on the page.</summary>
	/// <value>The header nodes.</value>
	public IEnumerable<LinkNode> LinkNodes => this.FindAll<LinkNode>();

	/// <summary>Gets the <see cref="TextNode"/>s in the main body of the page without looking inside links, templates, etc.</summary>
	/// <value>The header nodes.</value>
	public IEnumerable<TextNode> RootTextNodes => this.FindAll<TextNode>(null, false, false, 0);

	/// <summary>Gets the <see cref="TemplateNode"/>s on the page.</summary>
	/// <value>The header nodes.</value>
	public IEnumerable<TemplateNode> TemplateNodes => this.FindAll<TemplateNode>();

	/// <summary>Gets the <see cref="TextNode"/>s on the page.</summary>
	/// <value>The header nodes.</value>
	public IEnumerable<TextNode> TextNodes => this.FindAll<TextNode>();
	#endregion

	#region Public Methods

	/// <summary>Accepts a visitor to process the node.</summary>
	/// <param name="visitor">The visiting class.</param>
	public void Accept(IWikiNodeVisitor visitor) => visitor?.Visit(this);

	/// <summary>Adds text to the end of the collection.</summary>
	/// <param name="text">The text.</param>
	/// <remarks>Adds text to the final node in the collection if it's an <see cref="TextNode"/>; otherwise, creates a text node (via the factory) with the specified text and adds it to the collection.</remarks>
	public void AddText([Localizable(false)] string text)
	{
		ArgumentException.ThrowIfNullOrEmpty(text);
		if (this.Count > 0 && this[^1] is TextNode node)
		{
			node.Text += text;
		}
		else
		{
			this.Add(this.Factory.TextNode(text));
		}
	}

	/// <summary>Parses the provided text to the best of its ability before adding it to the current <see cref="WikiNodeCollection"/>.</summary>
	/// <remarks>Note that this parses <em>only</em> the text provided, so passing incomplete text for a node will result in incorrect nodes being added. For example, using AddParsed("[[Hello") and AddParsed("|Goodbye]])" will result in different nodes than using AddParsed("[[Hello|Goodbye]]").</remarks>
	/// <param name="text">The text to be added.</param>
	public void AddParsed([Localizable(false)] string text) => this.AddRange(this.Factory.Parse(text));

	/// <summary>Creates a shallow copy of the collection.</summary>
	/// <returns>A shallow copy of all nodes in the collection, along with the factory.</returns>
	public WikiNodeCollection Clone()
	{
		var nodes = new IWikiNode[this.Count];
		this.CopyTo(nodes);
		return new WikiNodeCollection(this.Factory, nodes);
	}

	/// <summary>Determines if the collection has any nodes of the specified type.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <returns><see langword="true"/> if any nodes of the specified type were found; otherwise, <see langword="false"/>.</returns>
	public bool Contains<T>()
		where T : IWikiNode => this.Find<T>() is not null;

	/// <summary>Determines if the collection has any nodes of the specified type that satisfy the conditions given.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <param name="condition">The condition a given node must satisfy.</param>
	/// <returns><see langword="true"/> if any nodes of the specified type were found that satisfied the specified condition; otherwise, <see langword="false"/>.</returns>
	public bool Contains<T>(Predicate<T>? condition)
		where T : class, IWikiNode => this.Find(condition, false, false, 0) is not null;

	/// <summary>Copies the surrounding whitespace from the current WikiNodeCollection to the provided value.</summary>
	/// <param name="value">The value to format.</param>
	/// <returns>The value with the same surrounding whitespace as the provided WikiNodeCollection.</returns>
	public string CopyFormatTo(string? value) => EmbeddedValue.CopyWhitespace(this.ToValue(), value);

	/// <summary>Finds the first node of the specified type.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <returns>The first node found, or null if no nodes of that type are in the collection.</returns>
	[return: MaybeNull]
	public T Find<T>()
		where T : IWikiNode => this.FindAll<T>().FirstOrDefault();

	/// <summary>Finds a single node of the specified type that satisfies the condition.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <param name="condition">The condition a given node must satisfy. If set to <see langword="null"/>, the first node that satisfies the remaining parameters will be returned.</param>
	/// <returns>The first node (or the last, for reverse searches) in the collection that is of the specified type and satisfies the condition.</returns>
	/// <remarks>For recursive searches, outer nodes that satisfy the condition are returned before inner nodes that satisfy the condition. For example, if searching for the template <c>{{Example}}</c> in the wiki code <c>{{Example|This is an embedded {{Example|example}}.}}</c>, the <c>{{Example|This is...}}</c> template will be returned, not the <c>{{Example|example}}</c> template.</remarks>
	[return: MaybeNull]
	public T Find<T>(Predicate<T>? condition)
		where T : class, IWikiNode => this.Find(condition, false, false, 0);

	/// <summary>Finds a single node of the specified type that satisfies the condition.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <param name="condition">The condition a given node must satisfy. If set to <see langword="null"/>, the first node that satisfies the remaining parameters will be returned.</param>
	/// <param name="reverse">Set to <see langword="true"/> to reverse the search direction.</param>
	/// <returns>The first node (or the last, for reverse searches) in the collection that is of the specified type and satisfies the condition.</returns>
	/// <remarks>For recursive searches, outer nodes that satisfy the condition are returned before inner nodes that satisfy the condition. For example, if searching for the template <c>{{Example}}</c> in the wiki code <c>{{Example|This is an embedded {{Example|example}}.}}</c>, the <c>{{Example|This is...}}</c> template will be returned, not the <c>{{Example|example}}</c> template.</remarks>
	[return: MaybeNull]
	public T Find<T>(Predicate<T>? condition, bool reverse)
		where T : class, IWikiNode => this.Find(condition, reverse, false, reverse ? this.Count - 1 : 0);

	/// <summary>Finds a single node of the specified type that satisfies the condition.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <param name="condition">The condition a given node must satisfy. If set to <see langword="null"/>, the first node that satisfies the remaining parameters will be returned.</param>
	/// <param name="reverse">Set to <see langword="true"/> to reverse the search direction.</param>
	/// <param name="recursive">Set to <see langword="true"/> to search all nodes recursively; otherwise, only the top level of nodes will be searched.</param>
	/// <param name="startAt">The node to start searching at (inclusive). May be <see langword="null"/>.</param>
	/// <returns>The first node (or the last, for reverse searches) in the collection that is of the specified type and satisfies the condition.</returns>
	/// <remarks>For recursive searches, outer nodes that satisfy the condition are returned before inner nodes that satisfy the condition. For example, if searching for the template <c>{{Example}}</c> in the wiki code <c>{{Example|This is an embedded {{Example|example}}.}}</c>, the <c>{{Example|This is...}}</c> template will be returned, not the <c>{{Example|example}}</c> template.</remarks>
	[return: MaybeNull]
	public T Find<T>(Predicate<T>? condition, bool reverse, bool recursive, int startAt)
		where T : class, IWikiNode =>
		this.FindAll(condition, reverse, recursive, startAt).FirstOrDefault();

	/// <summary>Finds all <see cref="LinkedListNode{T}"/>s with a <see cref="LinkedListNode{T}.Value">Value</see> of the specified type.</summary>
	/// <typeparam name="T">The type of node to find.</typeparam>
	/// <returns>The nodes in the collection that are of the specified type.</returns>
	/// <remarks>Outer nodes that satisfy the condition are returned before inner nodes that satisfy the condition. For example, if searching for the template <c>{{Example}}</c> in the wiki code <c>{{Example|This is an embedded {{Example|example}}.}}</c>, the <c>{{Example|This is...}}</c> template will be returned before the <c>{{Example|example}}</c> template.</remarks>
	public IEnumerable<T> FindAll<T>()
		where T : IWikiNode => this.FindAll<T>(null, false, true, 0);

	/// <summary>Finds all <see cref="LinkedListNode{T}"/>s with a <see cref="LinkedListNode{T}.Value">Value</see> of the specified type.</summary>
	/// <typeparam name="T">The type of node to find.</typeparam>
	/// <param name="condition">The condition a given node must satisfy. If set to <see langword="null"/>, the first node that satisfies the remaining parameters will be returned.</param>
	/// <returns>The nodes in the collection that are of the specified type.</returns>
	/// <remarks>Outer nodes that satisfy the condition are returned before inner nodes that satisfy the condition. For example, if searching for the template <c>{{Example}}</c> in the wiki code <c>{{Example|This is an embedded {{Example|example}}.}}</c>, the <c>{{Example|This is...}}</c> template will be returned before the <c>{{Example|example}}</c> template.</remarks>
	public IEnumerable<T> FindAll<T>(Predicate<T>? condition)
		where T : IWikiNode => this.FindAll(condition, false, true, 0);

	/// <summary>Finds all <see cref="LinkedListNode{T}"/>s with a <see cref="LinkedListNode{T}.Value">Value</see> of the specified type that satisfy the condition.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <param name="condition">The condition a given node must satisfy. If set to <see langword="null"/>, the first node that satisfies the remaining parameters will be returned.</param>
	/// <param name="reverse">Set to <see langword="true"/> to reverse the search direction.</param>
	/// <param name="recursive">Set to <see langword="true"/> to search all nodes recursively; otherwise, only the top level of nodes will be searched.</param>
	/// <param name="index">The node to start searching at (inclusive). May be <see langword="null"/>.</param>
	/// <returns>The first node (or the last, for reverse searches) in the collection that is of the specified type and satisfies the condition.</returns>
	/// <remarks>For recursive searches, outer nodes that satisfy the condition are returned before inner nodes that satisfy the condition. For example, if searching for the template <c>{{Example}}</c> in the wiki code <c>{{Example|This is an embedded {{Example|example}}.}}</c>, the <c>{{Example|This is...}}</c> template will be returned, not the <c>{{Example|example}}</c> template.</remarks>
	public IEnumerable<T> FindAll<T>(Predicate<T>? condition, bool reverse, bool recursive, int index)
		where T : IWikiNode
	{
		if (this.Count == 0)
		{
			yield break;
		}

		var increment = reverse ? -1 : 1;
		var pastEnd = reverse ? -1 : this.Count;
		while (index != pastEnd)
		{
			if (this[index] is T typedNode && (condition == null || condition(typedNode)))
			{
				yield return typedNode;
			}

			if (recursive && this[index] is IParentNode parent)
			{
				foreach (var childCollection in parent.NodeCollections)
				{
					foreach (var value in childCollection.FindAll(condition, reverse, recursive, 0))
					{
						yield return value;
					}
				}
			}

			index += increment;
		}
	}

	/// <summary>Finds a single link node, non-recursively, that satisfies the condition.</summary>
	/// <param name="condition">The condition the link node must satisfy.</param>
	/// <returns>The first link node that satisfies the condition.</returns>
	/// <remarks>For recursive searches, outer nodes that satisfy the condition are returned before inner nodes that satisfy the condition. For example, if searching for the template <c>{{Example}}</c> in the wiki code <c>{{Example|This is an embedded {{Example|example}}.}}</c>, the <c>{{Example|This is...}}</c> template will be returned, not the <c>{{Example|example}}</c> template.</remarks>
	public LinkNode? FindLink(Predicate<LinkNode> condition) => this.Find(condition);

	/// <summary>Gets the <see cref="LinkNode"/>s on the page.</summary>
	/// <param name="condition">The condition to condition.</param>
	/// <value>The header nodes.</value>
	public IEnumerable<LinkNode> FindLinks(Predicate<LinkNode> condition) => this.FindAll(condition);

	/// <summary>Finds a single link node, non-recursively, that satisfies the condition.</summary>
	/// <param name="condition">The condition the link node must satisfy.</param>
	/// <returns>The first link node that satisfies the condition.</returns>
	/// <remarks>For recursive searches, outer nodes that satisfy the condition are returned before inner nodes that satisfy the condition. For example, if searching for the template <c>{{Example}}</c> in the wiki code <c>{{Example|This is an embedded {{Example|example}}.}}</c>, the <c>{{Example|This is...}}</c> template will be returned, not the <c>{{Example|example}}</c> template.</remarks>
	public TemplateNode? FindTemplate(Predicate<TemplateNode> condition) => this.Find(condition);

	/// <summary>Gets the <see cref="LinkNode"/>s on the page.</summary>
	/// <param name="condition">The condition to condition.</param>
	/// <value>The header nodes.</value>
	public IEnumerable<TemplateNode> FindTemplates(Predicate<TemplateNode> condition) => this.FindAll(condition);

	/// <summary>Replaces all current content with the content of the sections provided.</summary>
	/// <param name="sections">The new sections for the page.</param>
	public void FromSections(IEnumerable<Section> sections)
	{
		ArgumentNullException.ThrowIfNull(sections);
		this.Clear();
		foreach (var section in sections)
		{
			if (section.Header is HeaderNode header)
			{
				this.Add(header);
			}

			this.AddRange(section.Content);
		}
	}

	/// <summary>Finds the index of the first node of type T that satisfies the predicate.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <param name="condition">The predicate.</param>
	/// <returns>The zero-based index of the first occurrence of an element that matches the conditions defined by <paramref name="condition"/>, if found; otherwise, -1.</returns>
	public int IndexOf<T>(Predicate<T> condition)
		where T : IWikiNode => this.FindIndex(item => item is T typedItem && condition(typedItem));

	/// <summary>Finds the index of the first node of type T that satisfies the predicate.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <param name="startIndex">The index at which to start the search.</param>
	/// <param name="condition">The predicate to condition.</param>
	/// <returns>The zero-based index of the first occurrence of an element that matches the conditions defined by <paramref name="condition"/>, if found; otherwise, -1.</returns>
	public int IndexOf<T>(int startIndex, Predicate<T> condition)
		where T : IWikiNode => this.FindIndex(startIndex, item => item is T typedItem && condition(typedItem));

	/// <summary>Finds the index of the next node of the specified type.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <param name="startIndex">The start index.</param>
	/// <returns>The zero-based index of the next node of the specified type, if found; otherwise, -1.</returns>
	/// <remarks>This method will not throw an exception if <paramref name="startIndex"/> is beyond the end of the collection. This is for convenience if the previous item of the same type was the last node in the collection.</remarks>
	public int IndexOf<T>(int startIndex)
		where T : IWikiNode => (startIndex >= this.Count) ? -1 : this.FindIndex(startIndex, item => item is T);

	/// <summary>Finds the first header with the specified text.</summary>
	/// <param name="headerText">Name of the header.</param>
	/// <returns>The first header with the specified text.</returns>
	/// <remarks>This is a temporary function until HeaderNode can be rewritten to work more like other nodes (i.e., without capturing trailing whitespace).</remarks>
	public int IndexOfHeader(string headerText) => this.IndexOf<HeaderNode>(header => header.GetTitleText(true).OrdinalEquals(headerText));

	/// <summary>Parses the provided text to the best of its ability before adding it to the current <see cref="WikiNodeCollection"/>.</summary>
	/// <remarks>Note that this parses <em>only</em> the text provided, so passing incomplete text for a node will result in incorrect nodes being added. For example, using AddParsed("[[Hello") and AddParsed("|Goodbye]])" will result in different nodes than using AddParsed("[[Hello|Goodbye]]").</remarks>
	/// <param name="index">This index at which to insert the text.</param>
	/// <param name="text">The text.</param>
	public void InsertParsed(int index, [Localizable(false)] string text) =>
		this.InsertRange(index, this.Factory.Parse(text));

	/// <summary>Adds text to the end of the collection.</summary>
	/// <param name="index">This index at which to insert the text.</param>
	/// <param name="text">The text.</param>
	/// <remarks>Adds text to the final node in the collection if it's an <see cref="TextNode"/>; otherwise, creates a text node (via the factory) with the specified text and adds it to the collection.</remarks>
	public void InsertText(int index, [Localizable(false)] string text)
	{
		if (index < 0 || index > this.Count)
		{
			throw new ArgumentOutOfRangeException(nameof(index));
		}

		if (string.IsNullOrEmpty(text))
		{
			return;
		}

		if (index < this.Count && this[index] is TextNode currentNode)
		{
			currentNode.Text = text + currentNode.Text;
		}
		else if (index != 0 && this[index - 1] is TextNode prevNode)
		{
			prevNode.Text += text;
		}
		else
		{
			this.Insert(index, this.Factory.TextNode(text));
		}
	}

	/// <summary>Finds the last index of the first node of type T that satisfies the predicate.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <param name="condition">The predicate.</param>
	/// <returns>The zero-based index of the first occurrence of an element that matches the conditions defined by <paramref name="condition"/>, if found; otherwise, -1.</returns>
	public int LastIndexOf<T>(Predicate<T> condition)
		where T : IWikiNode => this.FindLastIndex(item => item is T typedItem && condition(typedItem));

	/// <summary>Finds the last index of the first node of type T that satisfies the predicate.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <param name="startIndex">The index at which to start the search.</param>
	/// <param name="condition">The predicate to condition.</param>
	/// <returns>The zero-based index of the first occurrence of an element that matches the conditions defined by <paramref name="condition"/>, if found; otherwise, -1.</returns>
	public int LastIndexOf<T>(int startIndex, Predicate<T> condition)
		where T : IWikiNode => this.FindLastIndex(startIndex, item => item is T typedItem && condition(typedItem));

	/// <summary>Finds the last index of the next node of the specified type.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <param name="startIndex">The start index.</param>
	/// <returns>The zero-based index of the next node of the specified type, if found; otherwise, -1.</returns>
	/// <remarks>This method will not throw an exception if <paramref name="startIndex"/> is beyond the end of the collection. This is for convenience if the previous item of the same type was the last node in the collection.</remarks>
	public int LastIndexOf<T>(int startIndex)
		where T : IWikiNode => (startIndex >= this.Count) ? -1 : this.FindLastIndex(startIndex, item => item is T);

	/// <summary>Merges any adjacent TextNodes in the collection.</summary>
	/// <param name="recursive">if set to <see langword="true"/>, merges the entire tree.</param>
	/// <remarks>While the parser does this while parsing wiki text, user manipulation can lead to multiple adjacent TextNodes. Use this function if you require your tree to be well formed, or before intensive operations if you believe it could be heavily fragmented.</remarks>
	public void MergeText(bool recursive)
	{
		for (var i = this.Count - 1; i >= 0; i--)
		{
			if (i + 1 < this.Count && this[i] is TextNode currentText && this[i + 1] is TextNode nextText)
			{
				currentText.Text += nextText.Text;
				this.RemoveAt(i + 1);
			}
			else if (recursive && this[i] is IParentNode parent)
			{
				foreach (var childCollection in parent.NodeCollections)
				{
					childCollection.MergeText(recursive);
				}
			}
		}
	}

	/// <summary>Parses the given text for use with methods expecting <see cref="IWikiNode"/>s.</summary>
	/// <param name="text">The text to parse.</param>
	/// <returns>A new WikiNodeCollection created from the text.</returns>
	public IList<IWikiNode> Parse(string? text) => this.Factory.Parse(text);

	/// <summary>Replaces text found in all TextNode nodes.</summary>
	/// <param name="pattern">The Regex pattern to look for.</param>
	/// <param name="replacement">The text that should replace <paramref name="pattern"/>.</param>
	/// <param name="options">The RegexOptions to use.</param>
	/// <param name="replaceIn">The node types to replace.</param>
	/// <remarks>The replacement function should determine whether or not the current node will be replaced. If not, or if the function itself modified the list, it should return null; otherwise, it should return a new WikiNodeCollection that will replace the current node.
	/// </remarks>
	public void RegexReplace([StringSyntax(StringSyntaxAttribute.Regex, nameof(options))] string pattern, string replacement, RegexOptions options, ReplaceLocations replaceIn) =>
		RegexReplacePrivate(this, pattern, replacement, options, replaceIn);

	/// <summary>Replaces text found in all TextNode nodes.</summary>
	/// <param name="pattern">The Regex pattern to look for.</param>
	/// <param name="evaluator">The MatchEvaluator that should replace <paramref name="pattern"/>.</param>
	/// <param name="options">The RegexOptions to use.</param>
	/// <param name="replaceIn">The node types to replace.</param>
	/// <remarks>The replacement function should determine whether or not the current node will be replaced. If not, or if the function itself modified the list, it should return null; otherwise, it should return a new WikiNodeCollection that will replace the current node.
	/// </remarks>
	public void RegexReplace([StringSyntax(StringSyntaxAttribute.Regex, nameof(options))] string pattern, MatchEvaluator evaluator, RegexOptions options, ReplaceLocations replaceIn) =>
		RegexReplacePrivate(this, pattern, evaluator, options, replaceIn);

	/// <summary>Removes all nodes of the given type.</summary>
	/// <typeparam name="T">The type of node to remove. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	public void RemoveAll<T>()
		where T : IWikiNode => this.RemoveAll(node => node is T);

	/// <summary>Removes all nodes of the given type.</summary>
	/// <typeparam name="T">The type of node to find. Must be derived from <see cref="IWikiNode"/>.</typeparam>
	/// <param name="condition">The condition a given node must satisfy.</param>
	public void RemoveAll<T>(Predicate<T> condition)
		where T : IWikiNode => this.RemoveAll(node => node is T typedNode && condition(typedNode));

	/// <summary>Replaces the specified node with zero or more new nodes.</summary>
	/// <param name="replaceMethod">A function to replace a single node with a collection of new nodes.</param>
	/// <param name="searchReplacements">A value indicating whether replacement nodes should be searched for new matches.</param>
	/// <remarks>The replacement function should determine whether or not the current node will be replaced. If not, or if the function itself modified the list, it should return null; otherwise, it should return a new WikiNode collection that will replace the current node.
	/// </remarks>
	public void Replace(NodeReplacer replaceMethod, bool searchReplacements)
	{
		ArgumentNullException.ThrowIfNull(replaceMethod);

		var i = 0;
		while (i < this.Count)
		{
			var currentNode = this[i];
			if (replaceMethod(currentNode) is ICollection<IWikiNode> newNodes)
			{
				switch (newNodes.Count)
				{
					case 0:
						this.RemoveAt(i);
						break;
					case 1:
						var replacement = newNodes is IList<IWikiNode> list
							? list[0]
							: newNodes.First();

						if (ReferenceEquals(replacement, currentNode))
						{
							// Treat returning the exact same node as a no-op so it can still recurse into children.
							break;
						}

						this[i] = replacement;
						if (!searchReplacements)
						{
							i++;
						}

						continue;
					default:
						if (searchReplacements && newNodes.Any(n => ReferenceEquals(n, currentNode)))
						{
							throw new InvalidOperationException("NodeReplacer returned the input node inside its own replacement with searchReplacements enabled.");
						}

						this.RemoveAt(i);
						this.InsertRange(i, newNodes);
						if (!searchReplacements)
						{
							i += newNodes.Count;
						}

						continue;
				}

				continue;
			}

			if (currentNode is IParentNode parent)
			{
				foreach (var childCollection in parent.NodeCollections)
				{
					childCollection.Replace(replaceMethod, searchReplacements);
				}
			}

			i++;
		}
	}

	/// <summary>Replaces text found in all TextNode nodes and, optionally, all ICommentNodes.</summary>
	/// <param name="oldValue">The text to look for.</param>
	/// <param name="newValue">The text that should replace <paramref name="oldValue"/>.</param>
	/// <param name="comparisonType">The string comparison method to use.</param>
	/// <param name="replaceIn">The node types to replace.</param>
	/// <remarks>The replacement function should determine whether or not the current node will be replaced. If not, or if the function itself modified the list, it should return null; otherwise, it should return a new WikiNodeCollection that will replace the current node.
	/// </remarks>
	public void ReplaceText(string oldValue, string newValue, StringComparison comparisonType, ReplaceLocations replaceIn) => ReplaceTextPrivate(this, oldValue, newValue, comparisonType, replaceIn);

	/// <summary>Splits the collection at the given separator Regex pattern.</summary>
	/// <param name="separator">The <see cref="Regex"/> pattern to split on.</param>
	/// <remarks>This only searches root-level text nodes for the text. Anything deeper than that could potentially split links or templates.</remarks>
	/// <remarks>In the current design, all nodes except split text nodes are references to their original nodes.</remarks>
	/// <returns>An array of WikiNodeCollections split on the divider.</returns>
	public IList<WikiNodeCollection> Split(string separator)
	{
		// TODO: Add Split(string separator) function
		ArgumentException.ThrowIfNullOrEmpty(separator);
		var retval = new List<WikiNodeCollection>();
		var i = 0;
		var startNode = 0;
		var textIndex = 0;
		var startIndex = 0;
		while (i < this.Count)
		{
			if (this[i] is TextNode t && t.Text.IndexOf(separator, textIndex, StringComparison.Ordinal) is var matchIndex && matchIndex != -1)
			{
				var before = new WikiNodeCollection(this.Factory);
				if (this[startNode] is TextNode lastText)
				{
					int textEnd;
					if (i == startNode)
					{
						textEnd = matchIndex;
					}
					else
					{
						textEnd = lastText.Text.Length;
						startNode++;
					}

					if (textEnd > startIndex)
					{
						before.AddText(lastText.Text[startIndex..textEnd]);
					}
				}

				if (i > startNode)
				{
					before.AddRange(this[startNode..i]);
				}

				if (startNode != i && matchIndex > 0)
				{
					before.AddText(t.Text[0..matchIndex]);
				}

				textIndex = matchIndex + separator.Length;
				startNode = i;
				startIndex = textIndex;

				retval.Add(before);
			}
			else
			{
				textIndex = 0;
				i++;
			}
		}

		var remainder = new WikiNodeCollection(this.Factory);
		if (startNode < this.Count && this[startNode] is TextNode text)
		{
			if (startIndex < text.Text.Length)
			{
				remainder.AddText(text.Text[startIndex..]);
			}

			startNode++;
		}

		if (startNode < this.Count)
		{
			remainder.AddRange(this[startNode..]);
		}

		if (remainder.Count > 0)
		{
			retval.Add(remainder);
		}

		return retval;
	}

	/// <summary>Splits the collection at the given separator Regex pattern.</summary>
	/// <param name="pattern">The <see cref="Regex"/> pattern to split on.</param>
	/// <remarks>This only searches root-level text nodes for the text. Anything deeper than that could potentially split links or templates.</remarks>
	/// <param name="includeSeparator">If true, includes the separator in the results as its own entry in the array.</param>
	/// <remarks>In the current design, all nodes except split text nodes are references to their original nodes.</remarks>
	/// <returns>An array of WikiNodeCollections split on the divider.</returns>
	public IList<WikiNodeCollection> Split(Regex pattern, bool includeSeparator)
	{
		ArgumentNullException.ThrowIfNull(pattern);
		var retval = new List<WikiNodeCollection>();
		var i = 0;
		var startNode = 0;
		var textIndex = 0;
		var startIndex = 0;
		while (i < this.Count)
		{
			if (this[i] is TextNode t && pattern.Match(t.Text, textIndex) is Match match && match.Success)
			{
				var before = new WikiNodeCollection(this.Factory);
				if (this[startNode] is TextNode lastText)
				{
					int textEnd;
					if (i == startNode)
					{
						textEnd = match.Index;
					}
					else
					{
						textEnd = lastText.Text.Length;
						startNode++;
					}

					if (textEnd > startIndex)
					{
						before.AddText(lastText.Text[startIndex..textEnd]);
					}
				}

				if (i > startNode)
				{
					before.AddRange(this[startNode..i]);
				}

				if (startNode != i && match.Index > 0)
				{
					before.AddText(t.Text[0..match.Index]);
				}

				textIndex = match.Index + match.Length;
				startNode = i;
				startIndex = textIndex;

				retval.Add(before);

				if (includeSeparator)
				{
					before = new WikiNodeCollection(this.Factory);
					before.AddText(match.Value);
					retval.Add(before);
				}
			}
			else
			{
				textIndex = 0;
				i++;
			}
		}

		var remainder = new WikiNodeCollection(this.Factory);
		if (startNode < this.Count && this[startNode] is TextNode text)
		{
			if (startIndex < text.Text.Length)
			{
				remainder.AddText(text.Text[startIndex..]);
			}

			startNode++;
		}

		if (startNode < this.Count)
		{
			remainder.AddRange(this[startNode..]);
		}

		if (remainder.Count > 0)
		{
			retval.Add(remainder);
		}

		return retval;
	}

	/// <summary>Splits a page into its individual sections. </summary>
	/// <returns>An enumeration of the sections of the page.</returns>
	/// <remarks>It is the caller's responsibility to set the collection's <see cref="SectionCollection.Comparer">Comparer property</see> if needed.</remarks>
	public SectionCollection ToSections() => this.ToSections(6);

	/// <summary>Splits a page into its individual sections. </summary>
	/// <param name="level">Only split on sections of this level or less (i.e., a value of 2 splits on levels 1 and 2).</param>
	/// <returns>An enumeration of the sections of the page.</returns>
	/// <remarks>It is the caller's responsibility to set the collection's <see cref="SectionCollection.Comparer">Comparer property</see> if needed.</remarks>
	public SectionCollection ToSections(int level)
	{
		var sections = new SectionCollection(this.Factory, level);
		var section = new Section(null, new WikiNodeCollection(this.Factory));
		foreach (var node in this)
		{
			if (node is HeaderNode header && header.Level <= level)
			{
				if (section.Header != null || section.Content.Count > 0)
				{
					sections.Add(section);
				}

				section = new Section(header, new WikiNodeCollection(this.Factory));
			}
			else
			{
				section.Content.Add(node);
			}
		}

		sections.Add(section);
		return sections;
	}

	/// <summary>Trims whitespace from the beginning and end of the collection.</summary>
	/// <remarks>Note that this is a naive implementation that only looks at the first and last nodes of the collection. It is therefore recommended that you use <see cref="MergeText(bool)"/> first. This implementation also does not recurse, although this is unlikely to be an issue except in corner cases (e.g., a header node with trailing whitespace as the last entry in the collection).</remarks>
	public void Trim()
	{
		this.TrimStart();
		this.TrimEnd();
	}

	/// <summary>Trims whitespace from the end of the collection.</summary>
	public void TrimEnd()
	{
		if (this.Count == 0)
		{
			return;
		}

		switch (this[^1])
		{
			case CommentNode comment:
				comment.Comment = comment.Comment.TrimEnd();
				break;
			case HeaderNode header:
				header.Comment?.TrimStart();
				break;
			case TextNode text:
				text.Text = text.Text.TrimEnd();
				if (text.Text.Length == 0)
				{
					this.RemoveAt(this.Count - 1);
					this.TrimEnd();
				}

				break;
			default:
				break;
		}
	}

	/// <summary>Trims whitespace from the beginning of the collection.</summary>
	public void TrimStart()
	{
		if (this.Count == 0)
		{
			return;
		}

		switch (this[0])
		{
			case CommentNode comment:
				comment.Comment = comment.Comment.TrimStart();
				break;
			case HeaderNode header:
				header.Comment?.TrimStart();
				break;
			case TextNode text:
				text.Text = text.Text.TrimStart();
				if (text.Text.Length == 0)
				{
					this.RemoveAt(0);
					this.TrimStart();
				}

				break;
			default:
				break;
		}
	}
	#endregion

	#region Private Static Methods
	private static void RegexReplacePrivate(IEnumerable<IWikiNode> nodes, string pattern, string replacement, RegexOptions options, ReplaceLocations replaceIn)
	{
		foreach (var node in nodes)
		{
			switch (node)
			{
				case CommentNode comment:
					if (replaceIn.HasFlag(ReplaceLocations.Comments))
					{
						comment.Comment = Regex.Replace(comment.Comment, pattern, replacement, options, Globals.DefaultRegexTimeout);
					}

					break;
				case HeaderNode header:
					if (replaceIn.HasFlag(ReplaceLocations.Headers))
					{
						RegexReplacePrivate(header.Title, pattern, replacement, options, replaceIn | ReplaceLocations.Text);
					}

					break;
				case LinkNode link:
					if (replaceIn.HasFlag(ReplaceLocations.ParameterValues))
					{
						RegexReplacePrivate(link.Text, pattern, replacement, options, replaceIn | ReplaceLocations.Text);
					}

					break;
				case ParameterNode param:
					if (replaceIn.HasFlag(ReplaceLocations.ParameterValues))
					{
						RegexReplacePrivate(param.Value, pattern, replacement, options, replaceIn | ReplaceLocations.Text);
					}

					break;
				case TemplateNode template:
					if (replaceIn.HasFlag(ReplaceLocations.ParameterValues))
					{
						foreach (var param in template.Parameters)
						{
							RegexReplacePrivate(param.Value, pattern, replacement, options, replaceIn | ReplaceLocations.Text);
						}
					}

					break;
				case TextNode text:
					if (replaceIn.HasFlag(ReplaceLocations.Text))
					{
						text.Text = Regex.Replace(text.Text, pattern, replacement, options, Globals.DefaultRegexTimeout);
					}

					break;
				case ArgumentNode:
				case IgnoreNode:
				case TagNode:
					break;
				default:
					throw new InvalidOperationException("Unknown node type encountered.");
			}
		}
	}

	private static void RegexReplacePrivate(IEnumerable<IWikiNode> nodes, string pattern, MatchEvaluator evaluator, RegexOptions options, ReplaceLocations replaceIn)
	{
		foreach (var node in nodes)
		{
			switch (node)
			{
				case CommentNode comment:
					if (replaceIn.HasFlag(ReplaceLocations.Comments))
					{
						comment.Comment = Regex.Replace(comment.Comment, pattern, evaluator, options, Globals.DefaultRegexTimeout);
					}

					break;
				case HeaderNode header:
					if (replaceIn.HasFlag(ReplaceLocations.Headers))
					{
						RegexReplacePrivate(header.Title, pattern, evaluator, options, replaceIn | ReplaceLocations.Text);
					}

					break;
				case LinkNode link:
					if (replaceIn.HasFlag(ReplaceLocations.ParameterValues))
					{
						RegexReplacePrivate(link.Text, pattern, evaluator, options, replaceIn | ReplaceLocations.Text);
					}

					break;
				case ParameterNode param:
					if (replaceIn.HasFlag(ReplaceLocations.ParameterValues))
					{
						RegexReplacePrivate(param.Value, pattern, evaluator, options, replaceIn | ReplaceLocations.Text);
					}

					break;
				case TemplateNode template:
					if (replaceIn.HasFlag(ReplaceLocations.ParameterValues))
					{
						foreach (var param in template.Parameters)
						{
							RegexReplacePrivate(param.Value, pattern, evaluator, options, replaceIn | ReplaceLocations.Text);
						}
					}

					break;
				case TextNode text:
					if (replaceIn.HasFlag(ReplaceLocations.Text))
					{
						text.Text = Regex.Replace(text.Text, pattern, evaluator, options, Globals.DefaultRegexTimeout);
					}

					break;
				default:
					throw new InvalidOperationException("Unknown node type encountered.");
			}
		}
	}

	private static void ReplaceTextPrivate(IEnumerable<IWikiNode> nodes, string from, string to, StringComparison comparison, ReplaceLocations replaceIn)
	{
		foreach (var node in nodes)
		{
			switch (node)
			{
				case CommentNode comment:
					if (replaceIn.HasFlag(ReplaceLocations.Comments))
					{
						comment.Comment = comment.Comment.Replace(from, to, comparison);
					}

					break;
				case HeaderNode header:
					if (replaceIn.HasFlag(ReplaceLocations.Headers))
					{
						ReplaceTextPrivate(header.Title, from, to, comparison, replaceIn | ReplaceLocations.Text);
					}

					break;
				case LinkNode link:
					if (replaceIn.HasFlag(ReplaceLocations.ParameterValues))
					{
						ReplaceTextPrivate(link.Text, from, to, comparison, replaceIn | ReplaceLocations.Text);
					}

					break;
				case ParameterNode param:
					if (replaceIn.HasFlag(ReplaceLocations.ParameterValues))
					{
						ReplaceTextPrivate(param.Value, from, to, comparison, replaceIn | ReplaceLocations.Text);
					}

					break;
				case TemplateNode template:
					if (replaceIn.HasFlag(ReplaceLocations.ParameterValues))
					{
						foreach (var param in template.Parameters)
						{
							ReplaceTextPrivate(param.Value, from, to, comparison, replaceIn | ReplaceLocations.Text);
						}
					}

					break;
				case TextNode text:
					if (replaceIn.HasFlag(ReplaceLocations.Text))
					{
						text.Text = text.Text.Replace(from, to, comparison);
					}

					break;
				case ArgumentNode:
				case IgnoreNode:
				case TagNode:
					break;
				default:
					throw new InvalidOperationException("Unknown node type encountered.");
			}
		}
	}
	#endregion
}