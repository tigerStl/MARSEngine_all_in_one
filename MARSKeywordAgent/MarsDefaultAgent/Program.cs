using System.Text;
using Mars.ExternalAppAgent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using MarsDefaultAgent.Logging;

var builder = WebApplication.CreateBuilder(args);

// initialize logging as early as possible
LogHelper.Init();
LogHelper.LogMethodEntry("Program.Main", new { args });

// Default Kestrel port can be overridden by --port or -port argument handling below
builder.Services.AddSingleton<IExternalAppAgent, ExternalAppAgent>();

var app = builder.Build();

int port = 0;
// parse -port or --port
for (int i = 0; i < args.Length; i++)
{
    var a = args[i];
    if ((a == "-port" || a == "--port") && i + 1 < args.Length)
    {
        int.TryParse(args[i + 1], out port);
        break;
    }
}

// Always bind an explicit port so injected ClickMenuIcon (OP) can discover it via marsAgent.json.
if (port <= 0)
{
    port = 5010;
}

app.Urls.Clear();
app.Urls.Add($"http://*:{port}");
WriteMarsAgentJson(port);

LogHelper.Info($"Server starting. Port={port}");

app.MapGet("/", () => Results.Text("MarsDefaultAgent: ready", "text/plain"));

app.MapPost("/invoke", async (HttpContext http, IExternalAppAgent agent) =>
{
    try
    {
        using var reader = new StreamReader(http.Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync().ConfigureAwait(false);
        LogHelper.Info($"Incoming /invoke request body: {body}");

        if (string.IsNullOrWhiteSpace(body))
        {
            LogHelper.Warn("Empty body received for /invoke");
            return Results.BadRequest("empty body");
        }

        var obj = JsonConvert.DeserializeObject<JObject>(body)!;
        var action = (obj["action"] ?? obj["Action"])?.ToString();
        var payload = obj["payload"] ?? obj["Payload"] ?? new JObject();
        LogHelper.Info($"Parsed action={action} payload={payload}");

        if (string.IsNullOrWhiteSpace(action))
        {
            LogHelper.Warn("Missing action in request");
            return Results.BadRequest("missing action");
        }

        // Dispatch actions (case-insensitive)
        ExternalAppResult result;
        switch (action.Trim().ToLowerInvariant())
        {
            case "openexternalfile":
            case "openexternal":
            {
                var req = payload.ToObject<OpenExternalFileRequest>() ?? new OpenExternalFileRequest();
                LogHelper.LogMethodEntry("OpenExternalFile", req);
                result = agent.OpenExternalFile(req);
                break;
            }
            case "activeprocess":
            case "active":
            {
                var req = payload.ToObject<ActiveProcessRequest>() ?? new ActiveProcessRequest();
                LogHelper.LogMethodEntry("ActiveProcess", req);
                result = agent.ActiveProcess(req);
                break;
            }
            case "captureprocess":
            case "snapshot":
            {
                var req = payload.ToObject<CaptureProcessRequest>() ?? new CaptureProcessRequest();
                LogHelper.LogMethodEntry("CaptureProcess", req);
                result = agent.CaptureProcess(req);
                break;
            }
            case "closeprocess":
            case "close":
            {
                var req = payload.ToObject<CloseProcessRequest>() ?? new CloseProcessRequest();
                LogHelper.LogMethodEntry("CloseProcess", req);
                result = agent.CloseProcess(req);
                break;
            }
            case "leftmouseclick":
            case "leftclick":
            {
                var req = payload.ToObject<LeftMouseClickRequest>() ?? new LeftMouseClickRequest();
                int clickCount = req.ClickCount <= 0 ? 1 : req.ClickCount;
                LogHelper.LogMethodEntry("LeftMouseClick", req);
                LogHelper.Info($"Sending click to screen ({req.X},{req.Y}) clickCount={clickCount} (1=single,2=double)");
                result = agent.LeftMouseClick(req);
                LogHelper.Info($"Click sent result Success={result?.Success} Error={result?.ErrorMessage}");
                break;
            }
            default:
                LogHelper.Warn($"Unknown action requested: {action}");
                return Results.BadRequest($"unknown action: {action}");
        }

        var json = JsonConvert.SerializeObject(result);
        LogHelper.Info($"Action result: {json}");
        return Results.Text(json, "application/json");
    }
    catch (Exception ex)
    {
        LogHelper.Error("Unhandled exception in /invoke", ex);
        var error = JsonConvert.SerializeObject(new { Success = false, Error = ex.Message, Detail = ex.ToString() });
        return Results.Text(error, "application/json");
    }
});

app.Run();

/// <summary>
/// Writes runtime listen info next to MarsDefaultAgent.exe (the MARSAgent folder)
/// so injected MQCenter can resolve the invoke URL from &lt;dllDir&gt;/MARSAgent/marsAgent.json.
/// </summary>
static void WriteMarsAgentJson(int port)
{
    try
    {
        var dir = AppContext.BaseDirectory;
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "marsAgent.json");
        var payload = new
        {
            protocol = "http",
            host = "localhost",
            port,
            path = "/invoke"
        };
        File.WriteAllText(path, JsonConvert.SerializeObject(payload, Formatting.Indented));
        LogHelper.Info($"Wrote marsAgent.json: {path} port={port}");
    }
    catch (Exception ex)
    {
        LogHelper.Error($"Failed to write marsAgent.json for port {port}", ex);
    }
}

// Note: build the project to produce MarsDefaultAgent.exe
