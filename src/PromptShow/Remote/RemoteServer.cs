using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PromptShow.Core;

namespace PromptShow.Remote
{
    /// <summary>Commands any remote source (phone, Companion HTTP, OSC, gamepad) can send.</summary>
    public enum RemoteCommand
    {
        Play, Pause, PlayPause, Forward, Reverse, Faster, Slower, SpeedPreset, SpeedSet,
        Start, End, LineBack, LineForward, ScreenBack, ScreenForward,
        Marker, MarkerNext, MarkerPrev,
        Blackout, BlackoutOn, BlackoutOff,
        Live, LiveOn, LiveOff, OutputsOn, OutputsOff, Cursor, Position,
        Voice, VoiceOn, VoiceOff
    }

    /// <summary>Implemented by the main window. Calls may arrive on any thread.</summary>
    public interface IRemoteTarget
    {
        void Execute(RemoteCommand cmd, double arg);
        string StateJson();
    }

    public static class RemoteCommandParser
    {
        public static bool TryParse(string path, out RemoteCommand cmd)
        {
            var p = path.Trim('/').ToLowerInvariant();
            if (p.StartsWith("promptshow/")) p = p.Substring("promptshow/".Length);
            if (p.StartsWith("api/")) p = p.Substring("api/".Length);
            int c = p switch
            {
                "play" => (int)RemoteCommand.Play,
                "pause" or "stop" => (int)RemoteCommand.Pause,
                "toggle" or "playpause" or "go" => (int)RemoteCommand.PlayPause,
                "forward" or "fwd" => (int)RemoteCommand.Forward,
                "reverse" or "back" or "rev" => (int)RemoteCommand.Reverse,
                "faster" or "speed/up" => (int)RemoteCommand.Faster,
                "slower" or "speed/down" => (int)RemoteCommand.Slower,
                "speed" or "preset" => (int)RemoteCommand.SpeedPreset,
                "speed/set" => (int)RemoteCommand.SpeedSet,
                "start" or "top" or "home" => (int)RemoteCommand.Start,
                "end" => (int)RemoteCommand.End,
                "line/back" or "line/up" => (int)RemoteCommand.LineBack,
                "line/forward" or "line/down" => (int)RemoteCommand.LineForward,
                "screen/back" or "page/up" => (int)RemoteCommand.ScreenBack,
                "screen/forward" or "page/down" => (int)RemoteCommand.ScreenForward,
                "marker" or "key" or "chave" => (int)RemoteCommand.Marker,
                "marker/next" or "key/next" => (int)RemoteCommand.MarkerNext,
                "marker/prev" or "key/prev" => (int)RemoteCommand.MarkerPrev,
                "blackout" or "black" or "blackout/toggle" => (int)RemoteCommand.Blackout,
                "blackout/on" or "black/on" => (int)RemoteCommand.BlackoutOn,
                "blackout/off" or "black/off" => (int)RemoteCommand.BlackoutOff,
                "live" or "live/toggle" => (int)RemoteCommand.Live,
                "live/on" => (int)RemoteCommand.LiveOn,
                "live/off" => (int)RemoteCommand.LiveOff,
                "outputs/on" => (int)RemoteCommand.OutputsOn,
                "outputs/off" => (int)RemoteCommand.OutputsOff,
                "cursor" => (int)RemoteCommand.Cursor,
                "position" or "goto" => (int)RemoteCommand.Position,
                "voice" or "voice/toggle" => (int)RemoteCommand.Voice,
                "voice/on" => (int)RemoteCommand.VoiceOn,
                "voice/off" => (int)RemoteCommand.VoiceOff,
                _ => -1
            };
            cmd = (RemoteCommand)Math.Max(0, c);
            return c >= 0;
        }

        public static bool NeedsArg(RemoteCommand c) => c is RemoteCommand.SpeedPreset or RemoteCommand.SpeedSet or RemoteCommand.Marker or RemoteCommand.Position;

        public static string[] LocalAddresses()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => a.Address.ToString())
                    .Distinct()
                    .ToArray();
            }
            catch { return Array.Empty<string>(); }
        }
    }

    /// <summary>
    /// Tiny HTTP server (no admin rights / URL ACL needed) for Bitfocus Companion "Generic HTTP" and the phone remote.
    ///   GET or POST /api/toggle, /api/play, /api/pause, /api/forward, /api/reverse, /api/faster, /api/slower,
    ///               /api/speed/3, /api/speed/set/120, /api/start, /api/marker/2, /api/marker/next, /api/blackout/on …
    ///   GET /api/state → JSON      GET / → phone remote
    /// </summary>
    public sealed class HttpControlServer : IDisposable
    {
        private readonly IRemoteTarget _target;
        private TcpListener? _listener;
        private CancellationTokenSource? _cts;

        public int Port { get; private set; }
        public string? Error { get; private set; }

        public HttpControlServer(IRemoteTarget target) => _target = target;

        public bool Start(int port)
        {
            Stop();
            try
            {
                _listener = new TcpListener(IPAddress.Any, port);
                _listener.Start();
                Port = port;
                Error = null;
                _cts = new CancellationTokenSource();
                var l = _listener;
                var ct = _cts.Token;
                _ = Task.Run(() => AcceptLoop(l, ct));
                Log.Info($"HTTP control on port {port}");
                return true;
            }
            catch (Exception ex)
            {
                Error = Loc.L($"porta {port} ocupada", $"port {port} in use");
                Log.Error("HTTP bind", ex);
                _listener = null;
                return false;
            }
        }

        public void Stop()
        {
            try { _cts?.Cancel(); } catch { }
            try { _listener?.Stop(); } catch { }
            _listener = null;
        }

        private async Task AcceptLoop(TcpListener listener, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                    _ = Task.Run(() => HandleClient(client, ct));
                }
                catch (OperationCanceledException) { break; }
                catch (ObjectDisposedException) { break; }
                catch (Exception ex) { Log.Error("HTTP accept", ex); await Task.Delay(200).ConfigureAwait(false); }
            }
        }

        private async Task HandleClient(TcpClient client, CancellationToken ct)
        {
            using (client)
            {
                try
                {
                    using var stream = client.GetStream();
                    var buf = new byte[8192];
                    int read = 0;
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(3000);
                    while (read < buf.Length)
                    {
                        int n = await stream.ReadAsync(buf.AsMemory(read), timeout.Token).ConfigureAwait(false);
                        if (n == 0) break;
                        read += n;
                        if (Encoding.ASCII.GetString(buf, 0, read).Contains("\r\n\r\n")) break;
                    }
                    var header = Encoding.ASCII.GetString(buf, 0, read);
                    var first = header.Split("\r\n")[0].Split(' ');
                    if (first.Length < 2) return;
                    var method = first[0];
                    var path = Uri.UnescapeDataString(first[1].Split('?')[0]);

                    if (method == "OPTIONS") { await Respond(stream, 204, "text/plain", ""); return; }
                    if (path == "/" || path == "/index.html") { await Respond(stream, 200, "text/html; charset=utf-8", WebRemote.Page); return; }
                    if (path.Equals("/api/state", StringComparison.OrdinalIgnoreCase)) { await Respond(stream, 200, "application/json", _target.StateJson()); return; }

                    var segs = path.Trim('/').Split('/').ToList();
                    double arg = 0;
                    if (segs.Count > 1 && double.TryParse(segs[^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var a))
                    {
                        arg = a;
                        segs.RemoveAt(segs.Count - 1);
                    }
                    if (RemoteCommandParser.TryParse(string.Join('/', segs), out var cmd))
                    {
                        _target.Execute(cmd, arg);
                        await Task.Delay(30).ConfigureAwait(false);
                        await Respond(stream, 200, "application/json", _target.StateJson());
                    }
                    else await Respond(stream, 404, "application/json", "{\"error\":\"unknown command\"}");
                }
                catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException) { }
                catch (Exception ex) { Log.Error("HTTP client", ex); }
            }
        }

        private static async Task Respond(NetworkStream s, int code, string type, string body)
        {
            var bytes = Encoding.UTF8.GetBytes(body);
            var status = code switch { 200 => "OK", 204 => "No Content", 404 => "Not Found", _ => "Error" };
            var head = $"HTTP/1.1 {code} {status}\r\nContent-Type: {type}\r\nContent-Length: {bytes.Length}\r\n" +
                       "Access-Control-Allow-Origin: *\r\nAccess-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
                       "Cache-Control: no-store\r\nConnection: close\r\n\r\n";
            await s.WriteAsync(Encoding.ASCII.GetBytes(head)).ConfigureAwait(false);
            if (bytes.Length > 0) await s.WriteAsync(bytes).ConfigureAwait(false);
        }

        public void Dispose() => Stop();
    }

    /// <summary>OSC over UDP: /promptshow/toggle, /promptshow/speed 3, /promptshow/marker 2, /promptshow/blackout 1 …</summary>
    public sealed class OscServer : IDisposable
    {
        private readonly IRemoteTarget _target;
        private UdpClient? _udp;
        private CancellationTokenSource? _cts;

        public int Port { get; private set; }
        public string? Error { get; private set; }

        public OscServer(IRemoteTarget target) => _target = target;

        public bool Start(int port)
        {
            Stop();
            try
            {
                _udp = new UdpClient(new IPEndPoint(IPAddress.Any, port));
                Port = port;
                Error = null;
                _cts = new CancellationTokenSource();
                var u = _udp;
                var ct = _cts.Token;
                _ = Task.Run(() => Loop(u, ct));
                Log.Info($"OSC on UDP {port}");
                return true;
            }
            catch (Exception ex)
            {
                Error = Loc.L($"porta UDP {port} ocupada", $"UDP port {port} in use");
                Log.Error("OSC bind", ex);
                _udp = null;
                return false;
            }
        }

        public void Stop()
        {
            try { _cts?.Cancel(); } catch { }
            try { _udp?.Dispose(); } catch { }
            _udp = null;
        }

        private async Task Loop(UdpClient udp, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var res = await udp.ReceiveAsync(ct).ConfigureAwait(false);
                    foreach (var (address, args) in OscParser.Parse(res.Buffer)) Handle(address, args);
                }
                catch (OperationCanceledException) { break; }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) { }
                catch (Exception ex) { Log.Error("OSC receive", ex); }
            }
        }

        private void Handle(string address, List<object> args)
        {
            if (!RemoteCommandParser.TryParse(address, out var cmd)) return;
            double? num = args.Count > 0 ? OscParser.AsNumber(args[0]) : null;
            double arg = num ?? 0;

            if (num.HasValue && !RemoteCommandParser.NeedsArg(cmd))
            {
                switch (cmd)
                {
                    case RemoteCommand.Blackout: cmd = arg != 0 ? RemoteCommand.BlackoutOn : RemoteCommand.BlackoutOff; break;
                    case RemoteCommand.Live: cmd = arg != 0 ? RemoteCommand.LiveOn : RemoteCommand.LiveOff; break;
                    case RemoteCommand.Voice: cmd = arg != 0 ? RemoteCommand.VoiceOn : RemoteCommand.VoiceOff; break;
                    case RemoteCommand.Play: if (arg == 0) cmd = RemoteCommand.Pause; break;
                    default: if (arg == 0) return; break; // button release
                }
            }
            _target.Execute(cmd, arg);
        }

        public void Dispose() => Stop();
    }

    public static class OscParser
    {
        public static List<(string address, List<object> args)> Parse(byte[] data)
        {
            var result = new List<(string, List<object>)>();
            try { ParseInto(data, 0, data.Length, result, 0); } catch { }
            return result;
        }

        private static void ParseInto(byte[] d, int start, int end, List<(string, List<object>)> result, int depth)
        {
            if (depth > 8 || end - start < 4) return;
            int pos = start;
            var first = ReadString(d, ref pos, end);
            if (first == "#bundle")
            {
                pos += 8;
                while (pos + 4 <= end)
                {
                    int size = ReadInt(d, ref pos);
                    if (size <= 0 || pos + size > end) break;
                    ParseInto(d, pos, pos + size, result, depth + 1);
                    pos += size;
                }
                return;
            }
            if (!first.StartsWith('/')) return;
            var args = new List<object>();
            if (pos < end && d[pos] == (byte)',')
            {
                var tags = ReadString(d, ref pos, end);
                foreach (var t in tags.Skip(1))
                {
                    switch (t)
                    {
                        case 'i': args.Add(ReadInt(d, ref pos)); break;
                        case 'f':
                            {
                                var b = new[] { d[pos + 3], d[pos + 2], d[pos + 1], d[pos] };
                                if (!BitConverter.IsLittleEndian) Array.Reverse(b);
                                args.Add(BitConverter.ToSingle(b, 0));
                                pos += 4;
                                break;
                            }
                        case 's': args.Add(ReadString(d, ref pos, end)); break;
                        case 'T': args.Add(1); break;
                        case 'F': args.Add(0); break;
                        case 'h': case 'd': case 't': pos += 8; break;
                        case 'b': { int n = ReadInt(d, ref pos); pos += (n + 3) & ~3; break; }
                    }
                }
            }
            result.Add((first, args));
        }

        private static string ReadString(byte[] d, ref int pos, int end)
        {
            int s = pos;
            while (pos < end && d[pos] != 0) pos++;
            var str = Encoding.UTF8.GetString(d, s, pos - s);
            pos++;
            pos = (pos + 3) & ~3;
            return str;
        }

        private static int ReadInt(byte[] d, ref int pos)
        {
            int v = (d[pos] << 24) | (d[pos + 1] << 16) | (d[pos + 2] << 8) | d[pos + 3];
            pos += 4;
            return v;
        }

        public static double? AsNumber(object o) => o switch
        {
            int i => i,
            float f => f,
            string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) => v,
            _ => null
        };
    }

    internal static class WebRemote
    {
        private static readonly (string pt, string en)[] English =
        {
            ("<html lang=\"pt\">", "<html lang=\"en\">"), ("PROMPTSHOW · Comando", "PROMPTSHOW · Remote"),
            (">Restante<", ">Remaining<"), (">Velocidade<", ">Speed<"), ("◀ Trás", "◀ Back"), ("Frente ▶", "Forward ▶"),
            ("− Devagar", "− Slower"), ("+ Depressa", "+ Faster"), ("▲ Linha", "▲ Line"), ("⏮ Início", "⏮ Top"), ("▼ Linha", "▼ Line"),
            ("⟨ Chave", "⟨ Key"), ("Chave ⟩", "Key ⟩"), ("■ Ecrã negro", "■ Blackout"), ("● Ao vivo", "● Live"), (">Chaves<", ">Jump keys<"),
            ("'AO VIVO':(s.playing?'A ANDAR':'PAUSA')", "'LIVE':(s.playing?'RUNNING':'PAUSED')"), ("'❚❚ PAUSA'", "'❚❚ PAUSE'"),
            ("Sem chaves neste guião", "No jump keys in this script"),
        };

        public static string Page
        {
            get
            {
                if (!Loc.En) return Html;
                var h = Html;
                foreach (var (pt, en) in English) h = h.Replace(pt, en);
                return h;
            }
        }

        public const string Html = """
<!doctype html>
<html lang="pt"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1,user-scalable=no,viewport-fit=cover">
<meta name="theme-color" content="#0f1115"><meta name="apple-mobile-web-app-capable" content="yes">
<title>PROMPTSHOW · Comando</title>
<style>
:root{--bg:#0f1115;--p:#171a21;--p2:#1f232c;--l:#2c313c;--t:#e8eaf0;--m:#8c93a3;--a:#ff4d6d;--a2:#ffb020;--live:#e5303f}
*{box-sizing:border-box;-webkit-tap-highlight-color:transparent}
body{margin:0;background:var(--bg);color:var(--t);font-family:"Segoe UI",system-ui,-apple-system,sans-serif;padding:env(safe-area-inset-top) 12px 16px;user-select:none}
header{display:flex;align-items:center;gap:10px;padding:12px 2px 8px}
.logo{width:30px;height:30px;border-radius:8px;background:#12161f;display:grid;place-items:center;font-weight:800;color:#fff}
.logo b{color:var(--a);opacity:.7;transform:scaleX(-1);display:inline-block}
h1{font-size:16px;margin:0;letter-spacing:.5px;flex:1}
.chip{font-size:12px;font-weight:700;padding:4px 10px;border-radius:20px;background:var(--p2);color:var(--m)}
.chip.live{background:var(--live);color:#fff}
.card{background:var(--p);border:1px solid var(--l);border-radius:14px;padding:12px;margin:8px 0}
.row{display:flex;justify-content:space-between;align-items:baseline}
.big{font-size:30px;font-weight:700;font-variant-numeric:tabular-nums}
.small{font-size:12px;color:var(--m);text-transform:uppercase;letter-spacing:.6px}
.bar{height:8px;border-radius:4px;background:var(--p2);margin-top:10px;overflow:hidden}
.bar i{display:block;height:100%;width:0;background:linear-gradient(90deg,var(--a),var(--a2))}
.grid{display:grid;gap:8px;margin:8px 0}
.g2{grid-template-columns:1fr 1fr}.g3{grid-template-columns:repeat(3,1fr)}.g9{grid-template-columns:repeat(9,1fr)}
button{border:1px solid var(--l);border-radius:12px;background:var(--p2);color:var(--t);font:600 18px inherit;padding:16px 4px;font-family:inherit}
button:active{filter:brightness(1.5);transform:scale(.98)}
#play{width:100%;padding:26px;font-size:28px;background:var(--a);border-color:var(--a);color:#fff;margin:8px 0}
#play.on{background:#2a2f3b;border-color:var(--l)}
.preset{padding:12px 0;font-size:16px}.preset.on{background:var(--a2);color:#111;border-color:var(--a2)}
.on2{background:var(--live)!important;border-color:var(--live)!important;color:#fff}
#markers button{display:flex;align-items:center;gap:10px;width:100%;text-align:left;padding:12px;font-size:16px;margin:6px 0}
#markers i{width:12px;height:12px;border-radius:6px;flex:none}
#markers small{margin-left:auto;color:var(--m);font-family:Consolas,monospace}
footer{text-align:center;color:var(--m);font-size:11px;margin-top:14px}
.off{opacity:.45}
</style></head><body>
<header><div class="logo"><b>P</b>P</div><h1>PROMPTSHOW</h1><span id="chip" class="chip">—</span></header>
<div class="card" id="info">
 <div class="row"><div><div class="small">Restante</div><div class="big" id="rem">--:--</div></div>
 <div style="text-align:right"><div class="small">Velocidade</div><div class="big" id="spd">0</div></div></div>
 <div class="bar"><i id="prog"></i></div>
</div>
<button id="play" onclick="c('toggle')">▶ PLAY</button>
<div class="grid g2"><button onclick="c('reverse')">◀ Trás</button><button onclick="c('forward')">Frente ▶</button></div>
<div class="grid g2"><button onclick="c('slower')">− Devagar</button><button onclick="c('faster')">+ Depressa</button></div>
<div class="grid g9" id="presets"></div>
<div class="grid g3"><button onclick="c('line/back')">▲ Linha</button><button onclick="c('start')">⏮ Início</button><button onclick="c('line/forward')">▼ Linha</button></div>
<div class="grid g2"><button onclick="c('marker/prev')">⟨ Chave</button><button onclick="c('marker/next')">Chave ⟩</button></div>
<div class="grid g2"><button id="black" onclick="c('blackout')">■ Ecrã negro</button><button id="live" onclick="c('live')">● Ao vivo</button></div>
<div class="card"><div class="small">Chaves</div><div id="markers"></div></div>
<footer>PROMPTSHOW · Daniel Nunes · ShowKit</footer>
<script>
const P=document.getElementById('presets');
for(let i=1;i<=9;i++){const b=document.createElement('button');b.className='preset';b.textContent=i;b.onclick=()=>c('speed/'+i);P.appendChild(b)}
let mk='';
function fmt(s){if(s==null)return'--:--';s=Math.max(0,Math.round(s));const h=Math.floor(s/3600),m=Math.floor(s%3600/60),x=s%60;return(h?h+':':'')+String(m).padStart(2,'0')+':'+String(x).padStart(2,'0')}
function show(s){
 document.body.classList.remove('off');
 const ch=document.getElementById('chip');ch.textContent=s.live?'AO VIVO':(s.playing?'A ANDAR':'PAUSA');ch.className='chip'+(s.live?' live':'');
 document.getElementById('rem').textContent=fmt(s.remainingSeconds);
 document.getElementById('spd').textContent=(s.direction<0?'◀ ':'')+Math.round(s.speed);
 document.getElementById('prog').style.width=(s.progress*100).toFixed(1)+'%';
 const pl=document.getElementById('play');pl.textContent=s.playing?'❚❚ PAUSA':'▶ PLAY';pl.classList.toggle('on',s.playing);
 document.getElementById('black').classList.toggle('on2',s.blackout);
 document.getElementById('live').classList.toggle('on2',s.live);
 [...P.children].forEach((b,i)=>b.classList.toggle('on',s.preset===i+1));
 const key=JSON.stringify(s.markers);
 if(key!==mk){mk=key;const M=document.getElementById('markers');M.innerHTML='';
  if(!s.markers.length)M.innerHTML='<div class="small" style="padding:8px 0">Sem chaves neste guião</div>';
  s.markers.forEach(m=>{const b=document.createElement('button');b.innerHTML='<i></i><span></span><small></small>';
   b.querySelector('i').style.background=m.color;b.querySelector('span').textContent=m.name;b.querySelector('small').textContent=m.key;
   b.onclick=()=>c('marker/'+m.index);M.appendChild(b)})}
}
async function c(p){try{navigator.vibrate&&navigator.vibrate(12);show(await(await fetch('/api/'+p,{method:'POST'})).json())}catch(e){document.body.classList.add('off')}}
async function poll(){try{show(await(await fetch('/api/state')).json())}catch(e){document.body.classList.add('off')}setTimeout(poll,500)}
poll();
</script></body></html>
""";
    }
}
