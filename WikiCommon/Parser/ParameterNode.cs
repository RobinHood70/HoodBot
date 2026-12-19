namespace RobinHood70.WikiCommon.Parser;

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

#region Public Enumerations
/// <summary>The format to use when adding new parameters or reformatting existing ones.</summary>
public enum ParameterFormat
{
	/// <summary>Parameter whitespace will not be changed.</summary>
	Verbatim,

	/// <summary>Remove all trailing whitespace.</summary>
	PackedTrail,

	/// <summary>Remove all leading and trailing whitespace.</summary>
	Packed,

	/// <summary>Change trailing space to a single carriage return.</summary>
	OnePerLine,

	/// <summary>Replace leading and trailing space with the existing spacing, if the parameter already exists, or the spacing from the previous parameter of the same type (anon or named) for parameters that don't yet exist.</summary>
	Copy,
}
#endregion

/// <summary>Represents a parameter to a template or link.</summary>
public class ParameterNode : IWikiNode, IParentNode
{
	#region Constructors

	/// <summary>Initializes a new instance of the <see cref="ParameterNode"/> class.</summary>
	/// <param name="factory">The factory to use when creating new nodes.</param>
	/// <param name="name">The name.</param>
	/// <param name="value">The value.</param>
	public ParameterNode(IWikiNodeFactory factory, IEnumerable<IWikiNode>? name, IEnumerable<IWikiNode> value)
	{
		ArgumentNullException.ThrowIfNull(factory);
		ArgumentNullException.ThrowIfNull(value);
		this.Factory = factory;
		this.Name = name == null ? null : new WikiNodeCollection(factory, name);
		this.Value = new WikiNodeCollection(factory, value);
	}
	#endregion

	#region Public Properties

	/// <summary>Gets a value indicating whether this <see cref="ParameterNode">parameter</see> is anonymous.</summary>
	/// <value><see langword="true"/> if anonymous; otherwise, <see langword="false"/>.</value>
	public bool Anonymous => this.Name == null;

	/// <inheritdoc/>
	public IWikiNodeFactory Factory { get; }

	/// <summary>Gets the name of the parameter, if not anonymous.</summary>
	/// <value>The name.</value>
	public WikiNodeCollection? Name { get; private set; }

	/// <inheritdoc/>
	public IEnumerable<WikiNodeCollection> NodeCollections
	{
		get
		{
			if (this.Name != null)
			{
				yield return this.Name;
			}

			yield return this.Value;
		}
	}

	/// <summary>Gets the parameter value.</summary>
	/// <value>The value.</value>
	public WikiNodeCollection Value { get; }
	#endregion

	#region Public Static Methods

	/// <summary>Determines whether the specified parameter node is null or whitespace.</summary>
	/// <returns><see langword="true"/> if the parameter is null or consists entirely of whitespace; otherwise, <see langword="false"/>.</returns>
	/// <remarks>For the purposes of this method, whitespace is considered to be a single text node with whitespace. Anything else, including HTML comment nodes and other unvalued nodes, will cause this to return <see langword="false"/>.</remarks>
	public static bool IsNullOrWhitespace([NotNullWhen(false)] ParameterNode? param) => param is null || param.Value.Count switch
	{
		0 => true,
		1 => param.Value[0] is TextNode textNode && textNode.Text.TrimStart().Length == 0,
		_ => false,
	};

	/// <summary>Trims a parameter value according to the parameter format provided.</summary>
	/// <param name="value">The value to trim.</param>
	/// <param name="paramFormat">The parameter format.</param>
	/// <returns>The original value with appropriate whitespace.</returns>
	public static string TrimValue(string? value, ParameterFormat paramFormat)
	{
		value ??= string.Empty;
		return paramFormat switch
		{
			ParameterFormat.Verbatim => value,
			ParameterFormat.PackedTrail => value.TrimEnd(),
			ParameterFormat.Packed => value.Trim(),
			ParameterFormat.OnePerLine => value.TrimEnd() + '\n',
			ParameterFormat.Copy => value.Trim(),
			_ => value,
		};
	}
	#endregion

	#region Public Methods

	/// <summary>Accepts a visitor to process the node.</summary>
	/// <param name="visitor">The visiting class.</param>
	public void Accept(IWikiNodeVisitor visitor) => visitor?.Visit(this);

	/// <summary>Adds a name to a previously anonymous this.</summary>
	/// <param name="name">The name.</param>
	public void AddName(IEnumerable<IWikiNode> name)
	{
		ArgumentNullException.ThrowIfNull(name);
		this.Name = new WikiNodeCollection(this.Factory, name);
	}

	/// <summary>Changes the parameter from a named parameter to an anonymous one.</summary>
	public void Anonymize() => this.Name = null;

	/// <summary>Get the trimmed value of the this.</summary>
	/// <returns>The trimmed text of the parameter value.</returns>
	public string? GetNameText() => this.Name?.ToValue().Trim();

	/// <summary>Gets the parameter number if it's numeric.</summary>
	/// <returns>The parameter number if it's an integer; otherwise 0.</returns>
	public int GetNumberFromName()
	{
		if (this.Name is null)
		{
			return 0;
		}

		var text = this.Name.ToValue().Trim();
		return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var namedNumber)
			? namedNumber
			: 0;
	}

	/// <summary>Get the trimmed value of the this.</summary>
	/// <returns>The trimmed text of the parameter value.</returns>
	public string GetValueText(bool raw) => raw
		? this.Value.ToRaw().Trim()
		: this.Value.ToValue().Trim();

	/// <summary>Determines if a parameter is numeric.</summary>
	/// <returns><see langword="true"/> if the parameter is anonymous or if the parameter name is an integer; otherwise <see langword="false"/>.</returns>
	public bool IsNumeric() => this.Anonymous || this.GetNumberFromName() != 0;

	/// <summary>Sets the name to the specified text.</summary>
	/// <param name="name">The name.</param>
	public void SetName(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		this.SetName(this.Factory.Parse(name));
	}

	/// <summary>Sets the name from a list of nodes.</summary>
	/// <param name="name">The name.</param>
	public void SetName(IEnumerable<IWikiNode> name)
	{
		ArgumentNullException.ThrowIfNull(name);
		if (this.Name is null)
		{
			this.AddName(name);
		}
		else
		{
			this.Name.Clear();
			this.Name.AddRange(name);
		}
	}

	/// <summary>Sets the value to the specified text.</summary>
	/// <param name="value">The value. May not be null.</param>
	/// <param name="paramFormat">The desired parameter format.</param>
	public void SetValue(string? value, ParameterFormat paramFormat) => this.SetValueNoEscape(this.Factory.EscapeParameterText(value, this.Name is null), paramFormat);

	/// <summary>Special-purpose version of SetValue that sets the value without escaping it.</summary>
	/// <param name="value">The value. May not be null.</param>
	/// <param name="paramFormat">The desired parameter format.</param>
	public void SetValueNoEscape(string? value, ParameterFormat paramFormat)
	{
		// This method uses a different name rather than a boolean choice, since it will be very rare that you wouldn't want to escape the value.
		ArgumentNullException.ThrowIfNull(value);
		var paramValue = this.Value;
		value ??= string.Empty;
		if (paramFormat != ParameterFormat.Verbatim)
		{
			var oldValue = paramValue.ToRaw();
			value = value.Trim();
			if (paramFormat != ParameterFormat.Copy)
			{
				oldValue = TrimValue(oldValue, paramFormat);
			}

			value = EmbeddedValue.CopyWhitespace(oldValue, value);
		}

		paramValue.Clear();
		paramValue.AddParsed(value);
	}

	/// <summary>Converts a parameter to its raw key=value format without a leading pipe.</summary>
	public string ToKeyValue() => this.Name is WikiNodeCollection name
		? name.ToRaw() + '=' + this.GetValueText(true)
		: this.GetValueText(true);

	/// <summary>Updates a parameter only if it's not equal to the existing value, based on the comparer provided.</summary>
	/// <param name="value">The value to update to.</param>
	/// <param name="paramFormat">The type of formatting to apply to the parameter value.</param>
	/// <param name="comparer">The string comparer to define loose equality.</param>
	/// <remarks>
	/// This method can be used for things like case-insensitive checks or removing markup before determining whether the value should be updated.
	/// Note that the value will still be escaped before being compared, so if you want to compare unescaped values, you should use the <see cref="GetValueText()"/> method to get the existing value and compare it to the new value before calling this method.
	/// </remarks>
	public void Update(string value, ParameterFormat paramFormat, IEqualityComparer<string> comparer)
	{
		// TODO: Consider unescaping oldText rather than escaping value, since the escaping methods used may not match. The difficulty is that unescaping will be wiki-dependent.
		ArgumentNullException.ThrowIfNull(value);
		ArgumentNullException.ThrowIfNull(comparer);
		var oldText = this.GetValueText(false);
		value = this.Factory.EscapeParameterText(value, this.Name is null);
		if (!comparer.Equals(oldText, value))
		{
			this.SetValueNoEscape(value, paramFormat);
		}
	}
	#endregion

	#region Public Override Methods

	/// <summary>Returns a <see cref="string"/> that represents this instance.</summary>
	/// <returns>A <see cref="string"/> that represents this instance.</returns>
	public override string ToString()
	{
		// For simple name=value nodes, display the text; otherwise, display "name" and/or "value" as needed so we're not executing time-consuming processing here.
		var retval =
			this.Value.Count == 1 &&
			this.Value[0] is TextNode valueNode
				? valueNode.Text
				: "<value>";
		if (!this.Anonymous)
		{
			var name =
				this.Name is WikiNodeCollection nameNodes &&
				nameNodes.Count == 1 &&
				nameNodes[0] is TextNode nameNode
					? nameNode.Text
					: "<name>";
			retval = string.Concat(name, "=", retval);
		}

		return retval;
	}
	#endregion
}