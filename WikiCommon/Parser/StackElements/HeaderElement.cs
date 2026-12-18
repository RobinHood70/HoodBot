namespace RobinHood70.WikiCommon.Parser.StackElements;

using System;
using System.Collections.Generic;
using RobinHood70.CommonCode;
using RobinHood70.WikiCommon.Parser;

internal sealed class HeaderElement : StackElement
{
	#region Internal Constants
	internal const string CommentWhiteSpace = " \t";
	#endregion

	#region Fields
	private readonly int length;
	private readonly int startPos;
	#endregion

	#region Constructors
	internal HeaderElement(WikiStack stack, int length)
		: base(stack)
	{
		this.CurrentPiece.Nodes.Add(stack.Factory.TextNode(new string('=', length)));
		this.length = length;
		this.startPos = stack.Index;
	}
	#endregion

	#region Protected Override Properties
	internal override HeaderPiece CurrentPiece { get; } = new HeaderPiece();

	internal override string SearchString => SearchBase;
	#endregion

	#region Public Override Methods
	public override string ToString() => "h" + this.length.ToStringInvariant();
	#endregion

	#region Internal Override Methods
	internal override List<IWikiNode> Backtrack() => this.CurrentPiece.Nodes;

	internal override void Parse(char found)
	{
		if (found == '\n')
		{
			this.ParseClose();
		}
		else
		{
			this.Stack.ParseCharacter(found);
		}
	}

	internal void ParseClose()
	{
		var stack = this.Stack;
		var text = stack.Text;
		var piece = this.CurrentPiece;
		var searchStart = stack.Index - WikiStack.SpanReverse(text, CommentWhiteSpace, stack.Index);
		if (searchStart > 0 && searchStart - 1 == piece.CommentEnd)
		{
			searchStart = piece.VisualEnd - WikiStack.SpanReverse(text, CommentWhiteSpace, searchStart);
		}

		var equalsLength = WikiStack.SpanReverse(text, '=', searchStart);
		if (equalsLength > 0)
		{
			var endPos = searchStart - equalsLength;
			var count = endPos == this.startPos
				? equalsLength < 3
					? 0
					: Math.Min(6, (equalsLength - 1) / 2)
				: Math.Min(equalsLength, this.length);

			if (count > 0)
			{
				// TODO: Remove subparser if possible. Should work like templates and links with linear processing.
				var subparser = this.Stack.Factory;
				var innerStart = this.startPos + count;
				var innerText = text[innerStart..(searchStart - count)];
				var headerNodes = subparser.Parse(innerText);
				var commentNodes = searchStart < stack.Index ? subparser.Parse(text[searchStart..stack.Index]) : [];
				var header = this.Stack.Factory.HeaderNode(count, headerNodes, commentNodes);
				stack.Pop();
				stack.Top.CurrentPiece.Nodes.Add(header);
				return;
			}
		}

		stack.Pop();
		stack.Top.CurrentPiece.MergeText(piece.Nodes);
	}
	#endregion
}