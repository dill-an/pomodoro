using System;
using System.Collections.Generic;
using System.Linq;

namespace PomoCat.Core
{
    /// Sites that make the cat angry. "youtube.com" covers its subdomains; "reddit.com/r/all" covers one part of a site.
    public sealed class Blocklist
    {
        public static readonly string[] Suggested =
            { "youtube.com", "x.com", "twitter.com", "reddit.com", "instagram.com", "tiktok.com", "facebook.com", "netflix.com" };

        private readonly List<(string Host, string Path)> rules = new List<(string, string)>();

        /// Lines that aren't sites are dropped, as are repeats.
        public Blocklist(IEnumerable<string> lines)
        {
            foreach (var line in lines)
                if (Split(line, out var rule) && rule.Host.Contains(".") && !rules.Contains(rule)) rules.Add(rule);
        }

        public string[] Lines => rules.Select(r => r.Host + r.Path).ToArray();

        public bool Matches(string address)
        {
            var lower = address.Trim().ToLowerInvariant();
            if (!lower.StartsWith("http://") && !lower.StartsWith("https://")) return false;
            if (!Split(address, out var page)) return false;
            return rules.Any(r => (page.Host == r.Host || page.Host.EndsWith("." + r.Host))
                && (r.Path == "" || page.Path == r.Path || page.Path.StartsWith(r.Path + "/")));
        }

        /// Browsers hide "https://" in the address bar, so what's shown there may need it back.
        public bool MatchesShown(string shown)
        {
            shown = shown.Trim();
            if (shown == "") return false;
            return Matches(shown.Contains("://") || shown.StartsWith("about:") ? shown : "https://" + shown);
        }

        private static bool Split(string text, out (string Host, string Path) parts)
        {
            parts = ("", "");
            var trimmed = (text ?? "").Trim().ToLowerInvariant();
            if (trimmed == "" || trimmed.Any(char.IsWhiteSpace)) return false;
            if (!Uri.TryCreate(trimmed.Contains("://") ? trimmed : "https://" + trimmed, UriKind.Absolute, out var uri) || uri.Host == "") return false;
            var host = uri.Host.TrimEnd('.');
            if (host.StartsWith("www.")) host = host.Substring(4);
            parts = (host, uri.AbsolutePath.TrimEnd('/'));
            return true;
        }
    }
}
