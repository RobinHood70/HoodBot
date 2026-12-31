namespace RobinHood70.WallE.Eve.Modules;

using System.Text.RegularExpressions;
using RobinHood70.CommonCode;

internal static partial class Regexes
{
	[GeneratedRegex(@"\A(?<module>.*?)limit may not be over (?<limit>[0-9]+)", RegexOptions.Compiled, Globals.DefaultGeneratedRegexTimeout)]
	public static partial Regex LimitFinder { get; }

	[GeneratedRegex(@"\[(?<action>[^=]*?)=(?<restrictions>[^\]]*?)\] \((?<indef>indefinite|infinit[ey]|never)?(expires (?<expiry>.*?) \(UTC\))?\)", RegexOptions.Compiled | RegexOptions.ExplicitCapture, Globals.DefaultGeneratedRegexTimeout)]
	public static partial Regex ProtectionFinder { get; }

	[GeneratedRegex("Too many values .*?['\"](?<parameter>.*?)['\"].*?limit is (?<sizelimit>[0-9]+)", RegexOptions.Compiled, Globals.DefaultGeneratedRegexTimeout)]
	public static partial Regex TooManyFinder { get; }
}