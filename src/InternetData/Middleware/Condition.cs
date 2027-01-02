using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace InternetData.Middleware;

/// <summary>
/// Deciding whether an answer is worth blocking.
/// </summary>
/// <remarks>
/// <para>A condition is written in the shape of a served answer and keyed by the same names the
/// API uses, so what you write here reads like what you get back:</para>
/// <code>
/// new Condition { ["location"] = new Condition { ["country"] = new[] { "CU", "IR", "KP" } } }
/// new Condition { ["asn"] = new Condition { ["type"] = "education" } }
/// new Condition { ["is_vpn"] = true, ["vpn"] = new Condition { ["provider"] = "nordvpn" } }
/// new Condition { ["dcproxy"] = new Condition { ["hits"] = Bound.Gte(5) } }
/// </code>
/// <para>A rule on residential proxies or hosting also refuses people on iCloud Private Relay,
/// Apple's service for iPhone and Mac users, whose addresses are often seen as both. Test
/// <see cref="Result.IsRelay"/> first, in your own code, before acting on either.</para>
/// <para>A value may be a scalar (equality, strings without regard to case), a collection meaning
/// any-of, a <see cref="Bound"/> comparing a number, or a nested condition. A member set to
/// <c>false</c> or <c>null</c> is ignored entirely, and so is one among an any-of list's
/// alternatives - a condition states the positive signals you act on, so there is no way to write
/// "block when this is false", which would otherwise read as blocking everybody.</para>
/// </remarks>
public sealed class Condition : Dictionary<string, object?>
{
    /// <summary>An empty condition. Refused by <see cref="Validate"/>, as every empty one is.</summary>
    public Condition()
    {
    }

    /// <summary>Whether an answer satisfies any of the conditions, and should be blocked.</summary>
    public static bool Matches(IReadOnlyList<Condition> conditions, Result result)
    {
        Dictionary<string, object?> served = Served.Of(result);
        return conditions.Any(one => MatchesObject(one, served));
    }

    /// <summary>
    /// The members a condition names that this answer did not carry: a top-level member, or a paid
    /// one inside an object every plan gets, by its path (<c>location.city</c>).
    /// </summary>
    /// <remarks>
    /// <para>A field your plan does not include is absent rather than false, so a condition naming
    /// one can never match and the block would silently never fire. An empty object is a real
    /// answer, meaning the flag above it is false, so nothing inside one is reported:
    /// <c>vpn</c> present but <c>{}</c> is not a plan gap. A populated object carries every member
    /// the plan includes, so a member missing there is one. A number, a string or a flag holds no
    /// members, so a nested condition inside one can never match, and each of its terms is
    /// reported by its path too.</para>
    /// <para>A locally answered bogon reports nothing missing: it is synthesized in the widest
    /// shape, so every member is present but a user agent's verdict, which the API answers for a
    /// bogon and the client does not, and which no plan gap explains.</para>
    /// </remarks>
    public static IReadOnlyList<string> MissingMembers(
        IReadOnlyList<Condition> conditions, Result result)
    {
        if (result.IsBogon)
        {
            return [];
        }
        Dictionary<string, object?> served = Served.Of(result);
        var missing = new List<string>();
        foreach (Condition one in conditions)
        {
            CollectMissing(one, served, string.Empty, missing);
        }
        return missing;
    }

    /// <summary>
    /// Refuses an empty list of conditions, a condition that constrains nothing, and a bound written
    /// as a plain map.
    /// </summary>
    /// <remarks>
    /// <para>Ignoring <c>false</c> means <c>["is_vpn"] = false</c> and an empty condition have no
    /// terms left to satisfy, so they would match every answer and block all traffic. Nobody writes
    /// that on purpose, and failing when the middleware is built beats discovering it in
    /// production.</para>
    /// <para>A map such as <c>{ "gte": 5 }</c> under a member reads as a nested condition on a
    /// member named <c>gte</c>, which no answer holds, so it never matched: write it as
    /// <c>Bound.Gte(5)</c>. The refusal names the member's path.</para>
    /// <para>An empty list can never match a visitor, so it is refused: pass null to let everyone
    /// through.</para>
    /// </remarks>
    public static void Validate(IReadOnlyList<Condition>? conditions)
    {
        if (conditions is null)
        {
            return;
        }
        if (conditions.Count == 0)
        {
            throw new ArgumentException(
                "internetdata: block condition is an empty list, which constrains nothing and could "
                + "never match; leave it unset to let everyone through");
        }
        foreach (Condition one in conditions)
        {
            if (ConstraintCount(one) == 0)
            {
                throw new ArgumentException(
                    "internetdata: block condition constrains nothing, which would block every "
                    + "request; a member set to false or null is ignored, so state the positive "
                    + "signals you act on");
            }
            RefusePlainMapBounds(one, string.Empty);
        }
    }

    private static void RefusePlainMapBounds(object? condition, string path)
    {
        switch (condition)
        {
            case IDictionary map:
                // The condition itself is at no path, and its keys are members rather than a bound.
                if (path.Length > 0 && IsPlainBound(map))
                {
                    throw new ArgumentException(
                        $"internetdata: block condition {path} has a bound written as a plain map, which "
                        + "no answer can match; build it with Bound, as in Bound.Gte(5)");
                }
                foreach (DictionaryEntry entry in map)
                {
                    RefusePlainMapBounds(entry.Value, path.Length == 0 ? $"{entry.Key}" : $"{path}.{entry.Key}");
                }
                break;
            case string:
                break;
            case IEnumerable anyOf:
                foreach (object? entry in anyOf)
                {
                    RefusePlainMapBounds(entry, path);
                }
                break;
        }
    }

    // A map of nothing but bound operators names no member any answer holds.
    private static bool IsPlainBound(IDictionary map)
        => map.Count > 0 && map.Keys.Cast<object>().All(key => key is "gte" or "gt" or "lte" or "lt");

    /// <summary>How many leaf constraints a condition actually carries.</summary>
    public static int ConstraintCount(object? condition) => condition switch
    {
        null => 0,
        false => 0,
        Bound => 1,
        IDictionary map => map.Values.Cast<object?>().Sum(ConstraintCount),
        string => 1,
        IEnumerable list => list.Cast<object?>().Sum(ConstraintCount),
        _ => 1,
    };

    private static void CollectMissing(
        IDictionary condition, IDictionary served, string prefix, List<string> missing)
    {
        foreach (DictionaryEntry entry in condition)
        {
            if (ConstraintCount(entry.Value) == 0)
            {
                continue;
            }
            string key = (string)entry.Key;
            string path = prefix + key;
            if (!served.Contains(key))
            {
                if (!missing.Contains(path))
                {
                    missing.Add(path);
                }
                continue;
            }
            // A served list is never missing, and an object served empty is a real answer.
            if (entry.Value is not IDictionary nested || served[key] is IList or IDictionary { Count: 0 })
            {
                continue;
            }
            // A number, a string or a flag holds no members, so every term inside one is missing.
            IDictionary members = served[key] as IDictionary ?? new Dictionary<string, object?>();
            CollectMissing(nested, members, path + ".", missing);
        }
    }

    private static bool MatchesObject(IDictionary condition, object? value)
    {
        if (value is not IDictionary served)
        {
            return false;
        }
        foreach (DictionaryEntry entry in condition)
        {
            if (ConstraintCount(entry.Value) == 0)
            {
                continue;
            }
            string key = (string)entry.Key;
            object? got = served.Contains(key) ? served[key] : null;
            if (!MatchesValue(entry.Value, got))
            {
                return false;
            }
        }
        return true;
    }

    // An ABSENT member arrives here as null, which is exactly what "not in your plan" looks like.
    // Every branch below must therefore reject it, which is what makes an unserved member fail a
    // match rather than pass it.
    //
    // A member the answer holds as a list (`web`'s rows, `pubproxy.protocols`) matches when any
    // element matches the term, an object term matching one element whole; through 2.15.2 the term
    // was compared with the list itself and never matched.
    private static bool MatchesValue(object? want, object? got)
    {
        got = Unwrap(got);
        if (got is IList elements)
        {
            return elements.Cast<object?>().Any(element => MatchesValue(want, element));
        }
        switch (want)
        {
            case Bound bound:
                return bound.Matches(got);
            case string text:
                // Providers are lowercase slugs and countries uppercase codes on the wire, and a
                // caller should not have to know which, so a string compares without case.
                return got is string other
                    && string.Equals(text, other, StringComparison.OrdinalIgnoreCase);
            case bool flag:
                return got is bool actual && flag == actual;
            case IDictionary nested:
                return MatchesObject(nested, got);
            case IEnumerable anyOf:
                // An alternative naming nothing is skipped, as a member naming nothing is.
                return anyOf.Cast<object?>()
                    .Where(entry => ConstraintCount(entry) > 0)
                    .Any(entry => MatchesValue(entry, got));
            default:
                if (want is not null && Bound.TryAsDouble(want, out double wanted))
                {
                    return got is not null && Bound.TryAsDouble(got, out double actualNumber)
                        && wanted == actualNumber;
                }
                return Equals(want, got);
        }
    }

    // The detail objects come back as JsonElement, because that is what deserializing an arbitrary
    // shape gives. Comparing against one directly would fail every time.
    private static object? Unwrap(object? value) => value is JsonElement element
        ? element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => value,
        }
        : value;
}
