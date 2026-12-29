using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

public enum ProspectColumn
{
    Number,
    Score,
    Status,
    Name,
    Reply,
    Activity,
    Kind,
    Trial,
    World,
    Job,
    Location,
    Company,
}

public static class ProspectSort
{
    /// <summary>Sorts alphabetically by the text shown in a column (Fit by its number), then by name.</summary>
    public static List<Prospect> Sort(
        IEnumerable<Prospect> players, ProspectColumn column, bool descending, Func<Prospect, string> statusText,
        Func<Prospect, string> replyText, Func<Prospect, int> score)
    {
        Func<Prospect, string> text = column switch
        {
            ProspectColumn.Score => p => score(p).ToString("D3"),
            ProspectColumn.Status => statusText,
            ProspectColumn.Reply => replyText,
            ProspectColumn.Activity => p => p.ActivityText,
            ProspectColumn.Kind => p => p.KindText,
            ProspectColumn.Trial => p => p.TrialText,
            ProspectColumn.World => p => p.World,
            ProspectColumn.Job => p => p.Job,
            ProspectColumn.Location => p => p.Location,
            ProspectColumn.Company => p => p.CompanyTag,
            _ => p => p.Name,
        };
        var order = StringComparer.OrdinalIgnoreCase;
        var sorted = descending ? players.OrderByDescending(text, order) : players.OrderBy(text, order);
        return sorted.ThenBy(p => p.Name, order).ThenBy(p => p.World, order).ToList();
    }
}
