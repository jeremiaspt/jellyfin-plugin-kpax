using System.Net;
using KPAX;

var clock = new TestClock();
var tickets = new ExternalTickets(clock);
var peer = IPAddress.Parse("192.0.2.1");
var user = Guid.NewGuid();
var item = Guid.NewGuid();
string Issue() => tickets.Issue(user, "android", item, "free", "session", peer);
void Check(bool ok) { if (!ok) throw new Exception("External playback ticket assertion failed"); }

var key = Issue();
ExternalTickets.Grant Read(string method = "GET") =>
    tickets.Redeem(key, "session", item, "free", peer, Guid.Empty, method);
Check(Read("POST") == null);
Check(tickets.Issue(Guid.Empty, "android", item, "free", "session", peer) == null);
Check(tickets.Redeem(key, "another", item, "free", peer, Guid.Empty, "GET") == null);
Check(tickets.Redeem(key, "session", item, "pro", peer, Guid.Empty, "GET") == null);
Check(tickets.Redeem(key, "session", Guid.NewGuid(), "free", peer, Guid.Empty, "GET") == null);
Check(tickets.Redeem(key, "session", item, "free", IPAddress.Loopback, Guid.Empty, "GET") == null);
Check(tickets.Redeem(key, "session", item, "free", peer, Guid.NewGuid(), "GET") == null);
Check(Read("HEAD")?.User == user && Read("HEAD")?.Device == "android");
int successes = 0;
Parallel.For(0, 64, _ => { if (Read() != null) Interlocked.Increment(ref successes); });
Check(successes == 1 && Read() == null && Read("HEAD") == null);
key = Issue();
clock.Seconds = 29;
Check(Read("HEAD") != null);
clock.Seconds = 30;
Check(Read() == null);
for (var i = 0; i < 512; i++) Check(Issue() != null);
Check(Issue() == null);
clock.Seconds += 30;
Check(Issue() != null);
Console.WriteLine("OK: binding, probes, single use, concurrent requests, expiry and capacity");

sealed class TestClock : TimeProvider
{
    internal long Seconds;
    public override long GetTimestamp() => TimestampFrequency * Seconds;
}
