using System.Net;
using System.Security.Cryptography;

namespace KPAX;

// An external player receives a URL, not the Android client's authorization header.
// Never install a principal or forward this capability to another Jellyfin action.
public sealed class ExternalTickets(TimeProvider clock)
{
    internal const string Prefix = "kpaxvlc-";
    internal record Grant(Guid User, string Device, Guid Item, string Channel, string Session,
        IPAddress Peer, long Created);

    private readonly Dictionary<string, Grant> pending = new(StringComparer.Ordinal);
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    internal string Issue(Guid user, string device, Guid item, string channel, string session, IPAddress peer)
    {
        if (user == Guid.Empty || item == Guid.Empty || channel is not ("free" or "pro") ||
            string.IsNullOrWhiteSpace(session) || peer == null) return null;
        lock (pending)
        {
            var now = clock.GetTimestamp();
            foreach (var pair in pending.ToArray())
                if (clock.GetElapsedTime(pair.Value.Created, now) >= Lifetime)
                    pending.Remove(pair.Key);
            if (pending.Count >= 512) return null;
            var key = Prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            pending.Add(key, new(user, device, item, channel, session, peer.MapToIPv6(), now));
            return key;
        }
    }

    internal Grant Redeem(string key, string session, Guid item, string channel, IPAddress peer,
        Guid caller, string method)
    {
        if (method is not ("HEAD" or "GET") || peer == null || key == null ||
            key.Length != Prefix.Length + 48) return null;
        lock (pending)
        {
            if (!pending.TryGetValue(key, out var grant)) return null;
            if (clock.GetElapsedTime(grant.Created) >= Lifetime)
            {
                pending.Remove(key);
                return null;
            }
            if (grant.Session != session || grant.Item != item || grant.Channel != channel ||
                !grant.Peer.Equals(peer.MapToIPv6()) || (caller != Guid.Empty && caller != grant.User))
                return null;
            if (method == "GET") pending.Remove(key);
            return grant;
        }
    }
}
