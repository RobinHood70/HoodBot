namespace RobinHood70.WikiCommon.Parser;

using System.Collections.Generic;

/// <summary>Extension methods for <see cref="IWikiNode"/> and node collections.</summary>
public static class WikiNodeExtensions
{
	/// <param name="node">The node to convert.</param>
	extension(IWikiNode node)
	{
		/// <summary>Converts the <see cref="IWikiNode"/> to raw text.</summary>
		/// <returns>The converted node.</returns>
		public string ToRaw() => new WikiTextVisitor(true).Build(node);

		/// <summary>Converts the node to its value text.</summary>
		/// <returns>The converted node.</returns>
		public string ToValue() => new WikiTextVisitor(false).Build(node);
	}

	/// <param name="nodes">The nodes to convert.</param>
	extension(IEnumerable<IWikiNode> nodes)
	{
		/// <summary>Converts the node collection to raw text.</summary>
		/// <returns>The converted nodes.</returns>
		public string ToRaw() => new WikiTextVisitor(true).Build(nodes);

		/// <summary>Converts the node collection to its value text.</summary>
		/// <returns>The converted nodes.</returns>
		public string ToValue() => new WikiTextVisitor(false).Build(nodes);
	}
}