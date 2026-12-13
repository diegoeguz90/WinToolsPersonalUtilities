namespace PomodoroGlass.Core.Validation;

public static class DomainExpander
{
    private static readonly Dictionary<string, string[]> CompanionDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        ["facebook.com"] =
        [
            "web.facebook.com", "m.facebook.com", "mobile.facebook.com", "mbasic.facebook.com",
            "l.facebook.com", "lm.facebook.com", "graph.facebook.com", "b-graph.facebook.com",
            "edge-chat.facebook.com", "pixel.facebook.com", "fb.com", "www.fb.com",
            "fb.me", "www.fb.me", "connect.facebook.net", "fbcdn.net", "static.xx.fbcdn.net"
        ],
        ["fb.com"] =
        [
            "facebook.com", "www.facebook.com", "web.facebook.com", "m.facebook.com",
            "l.facebook.com", "fbcdn.net", "connect.facebook.net"
        ],
        ["youtube.com"] =
        [
            "m.youtube.com", "music.youtube.com", "youtu.be", "www.youtu.be"
        ],
        ["instagram.com"] =
        [
            "i.instagram.com", "graph.instagram.com"
        ],
        ["x.com"] =
        [
            "mobile.x.com", "api.x.com", "twitter.com", "www.twitter.com", "mobile.twitter.com"
        ],
        ["twitter.com"] =
        [
            "mobile.twitter.com", "x.com", "www.x.com", "mobile.x.com"
        ],
        ["tiktok.com"] =
        [
            "m.tiktok.com", "vm.tiktok.com", "vt.tiktok.com"
        ],
        ["reddit.com"] =
        [
            "old.reddit.com", "new.reddit.com", "np.reddit.com", "redd.it"
        ]
    };

    private static readonly string[] MetaCidrs =
    [
        "31.13.24.0/21",
        "31.13.64.0/18",
        "57.144.0.0/14",
        "66.220.144.0/20",
        "69.63.176.0/20",
        "69.171.224.0/19",
        "102.132.96.0/20",
        "129.134.0.0/16",
        "157.240.0.0/16",
        "163.70.128.0/17",
        "173.252.64.0/18",
        "185.60.216.0/22",
        "185.89.216.0/22",
        "2a03:2880::/32"
    ];

    private static readonly HashSet<string> MetaTriggerDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "facebook.com", "fb.com", "instagram.com", "messenger.com"
    };

    public static IReadOnlyList<string> ExpandedHosts(IEnumerable<string> domains)
    {
        List<string> result = [];
        HashSet<string> seen = new(StringComparer.Ordinal);

        void AppendIfValid(string host)
        {
            string normalized = host.Trim().ToLowerInvariant();
            if (DomainValidator.IsValidDomain(normalized) && seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        foreach (string domain in domains)
        {
            string clean = domain.Trim().ToLowerInvariant();
            AppendIfValid(clean);

            if (!clean.StartsWith("www.", StringComparison.Ordinal))
            {
                AppendIfValid($"www.{clean}");
            }

            if (CompanionDomains.TryGetValue(clean, out string[]? companions))
            {
                foreach (string companion in companions)
                {
                    AppendIfValid(companion);
                }
            }
        }

        return result;
    }

    public static IReadOnlyList<string> KnownCidrs(IEnumerable<string> domains)
    {
        bool usesMeta = domains.Any(d => MetaTriggerDomains.Contains(d.Trim()));
        return usesMeta ? MetaCidrs : [];
    }
}
