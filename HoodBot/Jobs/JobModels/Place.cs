namespace RobinHood70.HoodBot.Jobs.JobModels;

using System;
using System.Diagnostics.CodeAnalysis;
using RobinHood70.CommonCode;
using RobinHood70.HoodBot.Uesp;
using RobinHood70.Robby;

#region Public Enumerations
internal enum PlaceType
{
	Unknown,
	City,
	Settlement,
	House,
	Ship,
	Store,
}
#endregion

// Not captured: description|mapname|maplink|appendicon|housesize|housestyle|price|pricefurnished|priceunfurnished|requirements|unavailable|location
internal sealed class Place : IEquatable<Place>
{
	#region Constructors
	public Place(Page page)
	{
		ArgumentNullException.ThrowIfNull(page);
		var variables = (VariablesPageModule)page.Custom[VariablesPageModule.PropertyName];
		this.Alliance = variables.GetVariable("alliance");
		this.Key = page.Title.PageName;
		if (variables.GetVariable("modpage") is string mod)
		{
			var split = mod.Split(TextArrays.Colon, 2);
			this.Mod = split[^1];
		}

		this.Settlement = variables.GetVariable("settlement");
		this.Title = page.Title;
		this.TitleName = variables.GetVariable("titlename") ?? page.Title.PageName;
		this.TypeText = variables.GetVariable("type");
		this.Zone = variables.GetVariable("zone");
	}

	// For ad-hoc places created when no place was found.
	public Place(string titleName)
	{
		ArgumentNullException.ThrowIfNull(titleName);
		this.Key = titleName;
		this.TitleName = titleName;
	}
	#endregion

	#region Public Properties
	public string? Alliance { get; private set; }

	public string Key { get; }

	public string? Mod { get; }

	public PlaceType PlaceType { get; internal set; } // Should be redundant to TypeText, but this is taken from categories as opposed to the MT variables, so could differ.

	public string? Settlement { get; private set; }

	public Title? Title { get; private set; }

	public string TitleName { get; }

	public string? TypeText { get; private set; }

	public string? Zone { get; private set; }
	#endregion

	#region Operators
	public static bool operator ==(Place? left, Place? right) => left?.Equals(right) ?? (right is null);

	public static bool operator !=(Place? left, Place? right) => !(left == right);
	#endregion

	#region Public Static Methods
	public static Place Copy(string titleName, Place other)
	{
		ArgumentNullException.ThrowIfNull(titleName);
		ArgumentNullException.ThrowIfNull(other);
		Place retval = new(titleName)
		{
			Alliance = other.Alliance,
			Settlement = other.Settlement,
			Title = other.Title,
			PlaceType = other.PlaceType,
			TypeText = other.TypeText,
			Zone = other.Zone,
		};

		return retval;
	}
	#endregion

	#region Public Methods
	public bool Equals([AllowNull] Place other) => this.Key.OrdinalEquals(other?.Key);
	#endregion

	#region Public Override Methods
	public override bool Equals(object? obj) => this.Equals(obj as Place);

	public override int GetHashCode() => this.Key.GetHashCode(StringComparison.Ordinal);

	public override string? ToString() => this.Title is null ? this.TitleName : SiteLink.ToText(this.Title, LinkFormat.LabelName);
	#endregion
}