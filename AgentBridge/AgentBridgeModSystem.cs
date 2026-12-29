using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using Vintagestory.Client.NoObf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace AgentBridge;

public class AgentBridgeModSystem : ModSystem
{
    private static readonly string Prefix = $"http://127.0.0.1:{Environment.GetEnvironmentVariable("AGENT_BRIDGE_PORT") ?? "42425"}/";
    // A browser cannot add a custom header to a cross-origin request without a preflight, which the bridge never answers.
    private const string Header = "X-Agent-Bridge";
    private static readonly string[] Vitals = ["health", "oxygen", "bodyTemp", "wetness"];
    private const int ServerReplyWaitMs = 15000;
    private const int ClientReplyWaitMs = 1000;
    private const int ReplyQuietMs = 300;
    private const int LeaveDelayMs = 500;

    private ICoreClientAPI capi = null!;
    private ScreenshotCapture screenshots = null!;
    private HoverOverride hover = null!;
    private CrosshairPicking crosshair = null!;
    private UnfocusedKeys keys = null!;
    private SoundsPlaying sounds = null!;
    private SoundLog soundLog = null!;
    private FrameTimer frameTimer = null!;
    private EntityLoadBlackBox blackBox = null!;
    private HandbookRecipe recipes = null!;
    private HandbookLink links = null!;
    private FreeCamera freeCamera = null!;
    private LimbColours limbs = null!;
    private SwellReading? swell;
    private WaterPasses waterPasses = null!;
    private readonly HttpListener listener = new();

    public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

    public override void StartClientSide(ICoreClientAPI api)
    {
        capi = api;
        screenshots = new ScreenshotCapture(api);
        hover = new HoverOverride(api);
        crosshair = new CrosshairPicking();
        keys = new UnfocusedKeys();
        sounds = new SoundsPlaying(api);
        soundLog = new SoundLog(api, Mod.Logger);
        api.Event.LevelFinalize += new RainLog(api, Mod.Logger).Start;
        frameTimer = new FrameTimer(api);
        blackBox = new EntityLoadBlackBox(Mod.Logger);
        recipes = new HandbookRecipe(api);
        links = new HandbookLink(api);
        freeCamera = new FreeCamera(api);
        limbs = new LimbColours(api);
        waterPasses = new WaterPasses();
        if (api.ModLoader.IsModEnabled("roughseas")) swell = new SwellReading(api);
        listener.Prefixes.Add(Prefix);
        listener.Start();
        _ = Task.Run(Serve);
        Mod.Logger.Notification($"Agent bridge listening on {Prefix}");
    }

    public override void Dispose()
    {
        listener.Close();
        screenshots?.Dispose();
        hover?.Dispose();
        crosshair?.Dispose();
        keys?.Dispose();
        frameTimer?.Dispose();
        blackBox?.Dispose();
        soundLog?.Dispose();
        freeCamera?.Dispose();
        waterPasses?.Dispose();
    }

    private async Task Serve()
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception) when (!listener.IsListening)
            {
                return;
            }
            _ = Task.Run(() => Handle(context));
        }
    }

    private async Task Handle(HttpListenerContext context)
    {
        var response = context.Response;
        try
        {
            if (context.Request.Headers[Header] == null) throw new UnauthorizedAccessException($"Send the {Header} header, as bin/game does");

            var (body, contentType) = context.Request.Url!.AbsolutePath switch
            {
                "/chat" => (Encoding.UTF8.GetBytes(await Chat(context.Request)), "text/plain"),
                "/state" => (Encoding.UTF8.GetBytes(await OnMainThread(State)), "application/json"),
                "/screenshot" => (await screenshots.Next(context.Request.QueryString["gui"] != null), "image/png"),
                "/burst" => (Encoding.UTF8.GetBytes(await screenshots.Series(context.Request.QueryString["folder"] ?? throw new ArgumentException("Name the folder"),
                    int.Parse(context.Request.QueryString["count"] ?? "16", CultureInfo.InvariantCulture),
                    float.Parse(context.Request.QueryString["seconds"] ?? "1.5", CultureInfo.InvariantCulture),
                    context.Request.QueryString["gui"] != null)), "text/plain"),
                "/link" => (Encoding.UTF8.GetBytes(await OnMainThread(() => Link(context.Request.QueryString["href"]))), "text/plain"),
                "/recipe" => (Encoding.UTF8.GetBytes(await OnMainThread(() => recipes.Frame(context.Request.QueryString["output"], context.Request.QueryString["from"]))), "application/json"),
                "/scroll" => (Encoding.UTF8.GetBytes(await OnMainThread(() => Scroll(context.Request.QueryString["steps"]))), "text/plain"),
                "/slot-click" => (Encoding.UTF8.GetBytes(await OnMainThread(() => SlotClick(context.Request.QueryString))), "text/plain"),
                "/close-dialogs" =>(Encoding.UTF8.GetBytes(await OnMainThread(CloseDialogs)), "text/plain"),
                "/respawn" => (Encoding.UTF8.GetBytes(await OnMainThread(Respawn)), "text/plain"),
                "/look" => (Encoding.UTF8.GetBytes(await OnMainThread(() => Look(context.Request))), "application/json"),
                "/input" => (Encoding.UTF8.GetBytes(await Input(context.Request)), "application/json"),
                "/hover" => (Encoding.UTF8.GetBytes(await OnMainThread(() => Hover(context.Request.QueryString["entity"], context.Request.QueryString["box"], context.Request.QueryString["block"]))), "application/json"),
                "/fps" => (Encoding.UTF8.GetBytes(await frameTimer.Measure(double.Parse(context.Request.QueryString["seconds"] ?? "5", CultureInfo.InvariantCulture))), "application/json"),
                "/water" => (Encoding.UTF8.GetBytes(await waterPasses.Measure(double.Parse(context.Request.QueryString["seconds"] ?? "5", CultureInfo.InvariantCulture))), "application/json"),
                "/hotkey" =>(Encoding.UTF8.GetBytes(await OnMainThread(() => Hotkey(context.Request.QueryString["code"]))), "text/plain"),
                "/where" => (Encoding.UTF8.GetBytes(await OnMainThread(() => Where(context.Request.QueryString["entity"]))), "application/json"),
                "/camera" => (Encoding.UTF8.GetBytes(await OnMainThread(() => Camera(context.Request.QueryString))), "application/json"),
                "/limbs" => (Encoding.UTF8.GetBytes(await OnMainThread(() => limbs.Show(context.Request.QueryString["on"] != "0"))), "text/plain"),
                "/modicon" => (ModIcon(context.Request.QueryString["mod"] ?? "roughseas"), "image/png"),
                "/leave" => (Encoding.UTF8.GetBytes(Leave()), "text/plain"),
                _ => throw new FileNotFoundException("Unknown endpoint; bin/game help lists what the bridge does")
            };
            response.ContentType = contentType;
            await response.OutputStream.WriteAsync(body);
        }
        catch (Exception e)
        {
            response.StatusCode = e switch
            {
                UnauthorizedAccessException => 403,
                FileNotFoundException => 404,
                _ => 500
            };
            await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(e.Message + "\n"));
        }
        finally
        {
            response.Close();
        }
    }

    private async Task<string> Chat(HttpListenerRequest request)
    {
        var line = (await new StreamReader(request.InputStream).ReadToEndAsync()).Trim();
        var clientCommand = line.StartsWith('.');
        var wait = int.TryParse(request.QueryString["wait"], out var ms) ? ms : clientCommand ? ClientReplyWaitMs : ServerReplyWaitMs;
        var replies = new List<string>();
        long lastReply = 0;
        ChatLineDelegate collect = (_, message, _, _) =>
        {
            replies.Add(message);
            Volatile.Write(ref lastReply, Environment.TickCount64);
        };

        await OnMainThread(() =>
        {
            capi.Event.ChatMessage += collect;
            if (clientCommand) capi.TriggerChatMessage(line);
            else capi.SendChatMessage(line);
            return true;
        });
        var deadline = Environment.TickCount64 + wait;
        while (Environment.TickCount64 < deadline)
        {
            var last = Volatile.Read(ref lastReply);
            if (last > 0 && Environment.TickCount64 - last >= ReplyQuietMs) break;
            await Task.Delay(50);
        }
        return await OnMainThread(() =>
        {
            capi.Event.ChatMessage -= collect;
            return string.Join("\n", replies) + "\n";
        });
    }

    private string State()
    {
        var entity = capi.World.Player.Entity;
        var mount = entity.MountedOn?.MountSupplier?.OnEntity;
        return JsonSerializer.Serialize(new
        {
            pos = new { entity.Pos.X, entity.Pos.Y, entity.Pos.Z },
            centre = new { capi.World.DefaultSpawnPosition.X, capi.World.DefaultSpawnPosition.Z },
            camera = new { yaw = capi.World.Player.CameraYaw, pitch = capi.World.Player.CameraPitch },
            swimming = entity.Swimming,
            flying = capi.World.Player.WorldData.FreeMove,
            vitals = Vitals.ToDictionary(key => key, key => JsonNode.Parse(entity.WatchedAttributes[key]?.ToJsonToken() ?? "null")),
            hotbar = new
            {
                slot = capi.World.Player.InventoryManager.ActiveHotbarSlotNumber,
                item = capi.World.Player.InventoryManager.ActiveHotbarSlot?.Itemstack?.Collectible.Code.ToString()
            },
            mountedOn = mount == null ? null : new { mount.EntityId, code = mount.Code.ToString() },
            lookingAt = capi.World.Player.CurrentEntitySelection?.Entity.Code.ToString()
                ?? capi.World.Player.CurrentBlockSelection?.Block?.Code.ToString(),
            pickingRange = capi.World.Player.WorldData.PickingRange,
            reach = Reach(),
            nearby = capi.World.GetEntitiesAround(entity.Pos.XYZ, 16, 16, other => other != entity)
                .Select(other => new
                {
                    other.EntityId, code = other.Code.ToString(), other.Pos.X, other.Pos.Y, other.Pos.Z,
                    roll = (other.Properties.Client.Renderer as EntityShapeRenderer)?.xangle * GameMath.RAD2DEG,
                    pitch = (other.Properties.Client.Renderer as EntityShapeRenderer)?.zangle * GameMath.RAD2DEG,
                    swell = swell?.Of(other)
                }),
            sea = swell?.At(entity),
            sounds = sounds.Now(),
            calendar = capi.World.Calendar.PrettyDate(),
            paused = capi.IsGamePaused,
            dialogs = Dialogs().Select(dialog => dialog.DebugName)
        }) + "\n";
    }

    private object? Reach()
    {
        var player = capi.World.Player;
        if (player.CurrentEntitySelection is not { } selection) return null;

        var entity = player.Entity;
        var target = selection.Entity;
        var stack = player.InventoryManager.ActiveHotbarSlot?.Itemstack;
        var eye = entity.Pos.XYZ.Add(entity.LocalEyePos);
        double toBox = target.SelectionBox.ToDouble().Translate(target.Pos.X, target.Pos.Y, target.Pos.Z)
            .ShortestDistanceFrom(eye.X, eye.Y, eye.Z);
        double toHit = target.Pos.XYZ.Add(selection.HitPosition).DistanceTo(eye);
        float range = stack?.Collectible.GetAttackRange(stack) ?? GlobalConstants.DefaultAttackRange;
        var boxes = target.GetBehavior<EntityBehaviorSelectionBoxes>()?.selectionBoxes ?? [];
        var box = selection.SelectionBoxIndex > 0 && selection.SelectionBoxIndex <= boxes.Length ? boxes[selection.SelectionBoxIndex - 1].AttachPoint.Code : null;
        return new { selection.SelectionBoxIndex, box, toBox = Math.Round(toBox, 2), toHit = Math.Round(toHit, 2), range };
    }

    private string Look(HttpListenerRequest request)
    {
        var player = capi.World.Player;
        if (float.TryParse(request.QueryString["yaw"], CultureInfo.InvariantCulture, out var yaw)) player.CameraYaw = yaw;
        if (float.TryParse(request.QueryString["pitch"], CultureInfo.InvariantCulture, out var pitch)) player.CameraPitch = pitch;
        if (int.TryParse(request.QueryString["slot"], out var slot)) player.InventoryManager.ActiveHotbarSlotNumber = slot;
        if (long.TryParse(request.QueryString["entity"], out var id))
        {
            var target = capi.World.GetEntityById(id) ?? throw new FileNotFoundException($"No entity {id} near the player");
            var eye = player.Entity.Pos.XYZ.Add(player.Entity.LocalEyePos);
            var center = string.IsNullOrEmpty(request.QueryString["box"])
                ? FreeCamera.Middle(target)
                : PointOfBox(target, request.QueryString["box"]!, Fraction(request, "along", 0.5), Fraction(request, "up", 1), Fraction(request, "across", 0.5));
            var dx = center.X - eye.X;
            var dy = center.Y - eye.Y;
            var dz = center.Z - eye.Z;
            player.CameraYaw = (float)Math.Atan2(dx, dz);
            player.CameraPitch = (float)(Math.PI - Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz)));
        }
        player.Entity.BodyYaw = player.Entity.Pos.Yaw = player.CameraYaw;
        player.Entity.Pos.Pitch = player.CameraPitch;
        return State();
    }

    private static readonly Action<EntityBehaviorSelectionBoxes, Matrixf, AttachmentPointAndPose> BoxTransform =
        AccessTools.MethodDelegate<Action<EntityBehaviorSelectionBoxes, Matrixf, AttachmentPointAndPose>>(
            AccessTools.Method(typeof(EntityBehaviorSelectionBoxes), "applyBoxTransform"));

    private static double Fraction(HttpListenerRequest request, string key, double otherwise) =>
        double.TryParse(request.QueryString[key], CultureInfo.InvariantCulture, out var fraction) ? fraction : otherwise;

    private static Vec3d PointOfBox(Entity target, string box, double along, double up, double across)
    {
        var selection = target.GetBehavior<EntityBehaviorSelectionBoxes>()
            ?? throw new FileNotFoundException($"{target.Code} has no selection boxes");
        var apap = selection.selectionBoxes.FirstOrDefault(candidate => candidate.AttachPoint.Code == box)
            ?? throw new FileNotFoundException($"No selection box {box}; {target.Code} has {string.Join(", ", selection.selectionBoxes.Select(candidate => candidate.AttachPoint.Code))}");
        var matrix = new Matrixf();
        BoxTransform(selection, matrix, apap);
        return matrix.TransformVector(new Vec4d(along, up, across, 1)).XYZ.Add(target.Pos.XYZ);
    }

    private string Where(string? entity)
    {
        var target = long.TryParse(entity, out var id)
            ? capi.World.GetEntityById(id) ?? throw new FileNotFoundException($"No entity {id} near the player")
            : capi.World.Player.Entity;
        return JsonSerializer.Serialize(new { target.EntityId, code = target.Code.ToString(), target.Pos.X, target.Pos.Y, target.Pos.Z, target.Pos.Yaw,
            bodyYaw = (target as EntityAgent)?.BodyYaw }) + "\n";
    }

    private string Hover(string? entity, string? box, string? block)
    {
        hover.Block = null;
        if (block?.Split(',').Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray() is [var x, var y, var z])
        {
            hover.Target = null;
            hover.Block = new BlockPos((int)Math.Floor(x), (int)Math.Floor(y), (int)Math.Floor(z));
            hover.Hit = block.Contains('.') ? new Vec3d(x - Math.Floor(x), 1, z - Math.Floor(z)) : null;
            return JsonSerializer.Serialize(new { block = capi.World.BlockAccessor.GetBlock(hover.Block).Code.ToString() }) + "\n";
        }
        if (!long.TryParse(entity, out var id))
        {
            hover.Target = null;
            return "null\n";
        }

        var target = capi.World.GetEntityById(id) ?? throw new FileNotFoundException($"No entity {id} near the player");
        var boxes = target.GetBehavior<EntityBehaviorSelectionBoxes>()?.selectionBoxes ?? [];
        var index = string.IsNullOrEmpty(box) ? -1 : Array.FindIndex(boxes, apap => apap.AttachPoint.Code == box);
        if (!string.IsNullOrEmpty(box) && index < 0)
        {
            throw new FileNotFoundException($"No selection box {box}; {target.Code} has {string.Join(", ", boxes.Select(apap => apap.AttachPoint.Code))}");
        }
        hover.SelectionBoxIndex = index + 1;
        hover.Target = target;
        return JsonSerializer.Serialize(new { name = target.GetName(), info = target.GetInfoText() }) + "\n";
    }

    private async Task<string> Input(HttpListenerRequest request)
    {
        var keys = (request.QueryString["keys"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(key => (int)Enum.Parse<GlKeys>(key, true))
            .ToList();
        var mouse = request.QueryString["mouse"];
        var ms = request.QueryString["ms"];
        if (ms is "down" or "up")
        {
            await OnMainThread(() => Press(keys, mouse, ms == "down"));
            return await OnMainThread(State);
        }
        var hold = int.TryParse(ms, out var held) ? held : 100;

        await OnMainThread(() => Press(keys, mouse, true));
        try
        {
            await Task.Delay(hold);
        }
        finally
        {
            await OnMainThread(() => Press(keys, mouse, false));
        }
        return await OnMainThread(State);
    }

    private bool Press(List<int> keys, string? mouse, bool down)
    {
        foreach (var key in keys) capi.Input.KeyboardKeyState[key] = down;
        var buttons = capi.Input.InWorldMouseButton;
        switch (mouse)
        {
            case "left": buttons.Left = down; break;
            case "right": buttons.Right = down; break;
            case "middle": buttons.Middle = down; break;
        }
        return down;
    }

    private string Camera(System.Collections.Specialized.NameValueCollection query)
    {
        switch (query["mode"] ?? (query["on"] == null ? null : "free"))
        {
            case "free": break;
            case "first": return freeCamera.Mode(EnumCameraMode.FirstPerson);
            case "third": return freeCamera.Mode(EnumCameraMode.ThirdPerson);
            case "off": return freeCamera.Release();
            case null: return freeCamera.Describe();
            default: throw new ArgumentException("The camera's mode is free, first, third or off");
        }

        double Number(string key, double fallback) => double.TryParse(query[key], CultureInfo.InvariantCulture, out var value) ? value : fallback;
        long Id(string? name) => name == "player" ? capi.World.Player.Entity.EntityId : long.Parse(name!, CultureInfo.InvariantCulture);

        var from = new Station(Number("bearing", 0), Number("distance", 8), Number("height", 2));
        var to = query["seconds"] == null ? null : new Station(
            Number("toBearing", from.Bearing), Number("toDistance", from.Distance), Number("toHeight", from.Height));
        return freeCamera.Frame(new Shot(Id(query["on"] ?? "player"), from, to, Number("seconds", 0), query["look"] == null ? null : Id(query["look"]), query["hold"] == "1"));
    }

    private string Hotkey(string? code)
    {
        var hotkey = code == null ? null : capi.Input.GetHotKeyByCode(code);
        if (hotkey?.Handler == null)
        {
            return "Hotkey codes:\n" + string.Join("\n", capi.Input.HotKeys.Values.Select(key => $"{key.Code}  {key.Name}")) + "\n";
        }
        return hotkey.Handler(hotkey.CurrentMapping) + "\n";
    }

    private string Link(string? href)
    {
        var protocol = href?.Split("://")[0];
        if (protocol == null || !capi.LinkProtocols.TryGetValue(protocol, out var follow))
        {
            return "Link protocols: " + string.Join(", ", capi.LinkProtocols.Keys) + "\n";
        }
        follow(new LinkTextComponent(href));
        return $"Followed {href}\n" + links.Outcome(href!);
    }

    private byte[] ModIcon(string modid)
    {
        var mod = capi.ModLoader.GetMod(modid) ?? throw new FileNotFoundException($"No mod {modid} is loaded");
        var icon = mod.Icon ?? throw new FileNotFoundException($"{mod.Info.Name} has no icon");
        var path = Path.Combine(Path.GetTempPath(), $"agentbridge-modicon-{Guid.NewGuid()}.png");
        try
        {
            icon.Save(path);
            return File.ReadAllBytes(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private string Leave()
    {
        // Leaving disposes this mod and its listener; the delay lets the reply go out first.
        _ = Task.Delay(LeaveDelayMs).ContinueWith(_ => capi.Event.EnqueueMainThreadTask(
            () => ((ClientMain)capi.World).DestroyGameSession(gotDisconnected: false, EnumExitMode.SoftExit), "agentbridge"));
        return capi.IsSinglePlayer ? "Saving the world and leaving it\n" : "Leaving the server\n";
    }

    private string Scroll(string? steps)
    {
        var wheel = -int.Parse(steps ?? "1", CultureInfo.InvariantCulture);
        var scrolled = Dialogs().Where(dialog =>
        {
            var args = new MouseWheelEventArgs { delta = wheel, deltaPrecise = wheel };
            dialog.OnMouseWheel(args);
            return args.IsHandled;
        }).Select(dialog => dialog.DebugName).ToList();
        return string.Join("\n", scrolled) + "\n";
    }

    private string Respawn()
    {
        if (capi.World.Player.Entity.Alive) return "The player is alive\n";
        ((ClientMain)capi.World).Respawn();
        return "Respawning\n";
    }

    private string SlotClick(NameValueCollection query)
    {
        int slot = int.Parse(query["slot"] ?? throw new ArgumentException("Name the slot"), CultureInfo.InvariantCulture);
        var button = query["button"] == "right" ? EnumMouseButton.Right : EnumMouseButton.Left;
        var grid = Dialogs().SelectMany(dialog => dialog.Composers.Values)
            .Select(composer => composer.GetElement("slots"))
            .OfType<GuiElementItemSlotGridBase>()
            .FirstOrDefault() ?? throw new InvalidOperationException("No open dialog has a slot grid");
        grid.SlotClick(capi, slot, button, query["shift"] != null, false, false);
        var hand = capi.World.Player.InventoryManager.MouseItemSlot.Itemstack;
        return $"Clicked slot {slot} {button}; in hand: {(hand == null ? "nothing" : $"{hand.StackSize} {hand.Collectible.Code}")}\n";
    }

    private string CloseDialogs()
    {
        var closed = Dialogs().Where(dialog => dialog.TryClose()).Select(dialog => dialog.DebugName).ToList();
        return string.Join("\n", closed) + "\n";
    }

    private IEnumerable<GuiDialog> Dialogs() =>
        capi.Gui.OpenedGuis.Where(dialog => dialog.DialogType == EnumDialogType.Dialog).ToList();

    private Task<T> OnMainThread<T>(Func<T> action)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        capi.Event.EnqueueMainThreadTask(() =>
        {
            try
            {
                result.SetResult(action());
            }
            catch (Exception e)
            {
                result.SetException(e);
            }
        }, "agentbridge");
        return result.Task;
    }
}
