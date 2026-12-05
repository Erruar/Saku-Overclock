using System.Collections.Concurrent;
using System.Text.Json;
using Saku_Overclock.Contracts.Services;
using Saku_Overclock.Shared;
using Saku_Overclock.Shared.Contracts;
using Saku_Overclock.Shared.Ipc;
using Saku_Overclock.Shared.Models;

namespace Saku_Overclock.Services;

public class PresetManagerService : IPresetManagerService, IDisposable
{
    private readonly IpcConnectionService _ipc;
    private readonly IAppSettingsService _appSettings;
    private Preset[] _cache = [];
    private readonly Lock _lock = new();
    private readonly ConcurrentDictionary<int, (CancellationTokenSource Cts, Preset Preset)> _pendingSaves = new();

    public event Action? PresetsUpdated; // Event for UI

    public PresetManagerService(IpcConnectionService ipc, IAppSettingsService appSettings)
    {
        _ipc = ipc;
        _appSettings = appSettings;
        _ipc.OnEvent += OnIpcEvent;
    }

    public Preset[] Presets
    {
        get { lock (_lock) return _cache; }
        set { lock (_lock) _cache = value; }
    }

    public async Task LoadSettingsAsync()
    {
        var json = await _ipc.SendCommandAsync("Get_Presets");
        if (string.IsNullOrEmpty(json)) return;
        var loaded = JsonSerializer.Deserialize(json, IpcJsonContext.Default.PresetArray);
        if (loaded != null) { lock (_lock) _cache = loaded; }
        PresetsUpdated?.Invoke();
    }

    private void OnIpcEvent(string name, string payload)
    {
        switch (name)
        {
            case "PresetManager_PresetsChanged":
                var full = JsonSerializer.Deserialize(payload, IpcJsonContext.Default.PresetArray);
                if (full != null) lock (_lock) _cache = full;
                PresetsUpdated?.Invoke();
                break;

            case "PresetManager_PresetChanged":
                var msg = JsonSerializer.Deserialize(payload, IpcJsonContext.Default.PresetUpdateMessage);
                if (msg != null)
                {
                    lock (_lock)
                    {
                        if (msg.Index >= 0 && msg.Index < _cache.Length)
                            _cache[msg.Index] = msg.Preset;
                    }
                    PresetsUpdated?.Invoke();
                }
                break;
        }
    }


    public void UpdatePreset(int index, Preset preset)
    {
        lock (_lock)
        {
            if (index < 0 || index >= _cache.Length) return;
            _cache[index] = preset;
        }
        PresetsUpdated?.Invoke();
        ScheduleSend(index, preset);
    }
    
    public void UpdatePreset(int index)
    {
        PresetsUpdated?.Invoke();
        ScheduleSend(index, _cache[index]);
    }
    
    public void UpdatePreset()
    {
        var index = _appSettings.Preset;
        if (index < 0 || index >= _cache.Length) return;
        PresetsUpdated?.Invoke();
        ScheduleSend(index, _cache[index]);
    }

    private void ScheduleSend(int index, Preset preset)
    {
        if (_pendingSaves.TryRemove(index, out var old)) old.Cts.Cancel();

        var cts = new CancellationTokenSource();
        _pendingSaves[index] = (cts, preset);
        var token = cts.Token;

        _ = Task.Run(async () =>
        {
            try { await Task.Delay(250, token); }
            catch (TaskCanceledException) { return; }

            await SendPresetAsync(index, preset, token);

            _pendingSaves.TryRemove(index, out _);
        }, token);
    }

    private Task SendPresetAsync(int index, Preset preset, CancellationToken token = default)
    {
        var msg = new PresetUpdateMessage { Index = index, Preset = preset };
        var json = JsonSerializer.Serialize(msg, IpcJsonContext.Default.PresetUpdateMessage);
        return _ipc.SendCommandAsync("Set_Preset", json, token);
    }

    private void FlushPendingSaves()
    {
        // Delayed saves are tied to indexes: they must be sent before indexes move
        foreach (var index in _pendingSaves.Keys)
        {
            if (!_pendingSaves.TryRemove(index, out var pending)) continue;

            pending.Cts.Cancel();
            // Command is written to channel synchronously, order is preserved
            _ = SendPresetAsync(index, pending.Preset); 
        }
    }

    public async Task<bool> MovePresetAsync(int oldIndex, int newIndex)
    {
        FlushPendingSaves();

        lock (_lock)
        {
            if (oldIndex < 0 || oldIndex >= _cache.Length || newIndex < 0 || newIndex >= _cache.Length) return false;

            var presets = _cache.ToList();
            var preset = presets[oldIndex];
            presets.RemoveAt(oldIndex);
            presets.Insert(newIndex, preset);
            _cache = [.. presets];
        }

        var json = JsonSerializer.Serialize(new[] { oldIndex, newIndex }, IpcJsonContext.Default.Int32Array);
        var res = await _ipc.SendCommandAsync("Move_Preset", json);
        ApplyFullResponse(res);
        return !string.IsNullOrEmpty(res);
    }

    public async Task AddPresetAsync(Preset preset)
    {
        var json = JsonSerializer.Serialize(preset, IpcJsonContext.Default.Preset);
        var res = await _ipc.SendCommandAsync("Add_Preset", json);
        ApplyFullResponse(res);
    }

    public async Task AddPremadePresetAsync(AddPremadePresetRequest request)
    {
        var json = JsonSerializer.Serialize(request, IpcJsonContext.Default.AddPremadePresetRequest);
        var res = await _ipc.SendCommandAsync("Add_Premade_Preset", json);
        ApplyFullResponse(res);
    }

    public async Task RemovePresetAsync(int index)
    {
        FlushPendingSaves();
        var json = JsonSerializer.Serialize(index, IpcJsonContext.Default.Int32);
        var res = await _ipc.SendCommandAsync("Remove_Preset", json);
        ApplyFullResponse(res);
    }

    public async Task RemovePresetsAsync(int[] indices)
    {
        FlushPendingSaves();
        var json = JsonSerializer.Serialize(indices, IpcJsonContext.Default.Int32Array);
        var res = await _ipc.SendCommandAsync("Remove_Presets", json);
        ApplyFullResponse(res);
    }

    public async Task ImportPresetsAsync(string folder, string file, bool append = false)
    {
        var req = new ImportPresetsRequest { Folder = folder, File = file, Append = append };
        var json = JsonSerializer.Serialize(req, IpcJsonContext.Default.ImportPresetsRequest);
        var res = await _ipc.SendCommandAsync("Import_Presets", json);
        if (string.IsNullOrEmpty(res)) throw new InvalidOperationException("Failed to import presets");
        ApplyFullResponse(res);
    }

    public async Task ExportPresetAsync(int index, string folder, string file)
    {
        var req = new ExportPresetRequest { Index = index, Folder = folder, File = file };
        var json = JsonSerializer.Serialize(req, IpcJsonContext.Default.ExportPresetRequest);
        var res = await _ipc.SendCommandAsync("Export_Preset", json);
        if (res is null) throw new InvalidOperationException("Failed to export preset");
    }
    
    public async Task ExportPresetsAsync(int[] indices, string folder, string file)
    {
        var req = new ExportPresetsRequest { Indices = indices, Folder = folder, File = file };
        var json = JsonSerializer.Serialize(req, IpcJsonContext.Default.ExportPresetsRequest);
        var res = await _ipc.SendCommandAsync("Export_Presets", json);
        if (res is null) throw new InvalidOperationException("Failed to export preset");
    }

    public async Task ExportAllPresetsAsync(string folder, string file)
    {
        var req = new ExportAllPresetsRequest { Folder = folder, File = file };
        var json = JsonSerializer.Serialize(req, IpcJsonContext.Default.ExportAllPresetsRequest);
        await _ipc.SendCommandAsync("Export_All_Presets", json);
    }

    public async Task<PresetId> GetNextPresetAsync(PresetCycleScope scope)
    {
        var req = new SwitchPresetRequest { Scope = scope };
        var json = await _ipc.SendCommandAsync("Get_Next_Preset",
            JsonSerializer.Serialize(req, IpcJsonContext.Default.SwitchPresetRequest));
        var id = JsonSerializer.Deserialize(json, IpcJsonContext.Default.PresetId);
        return id;
    }

    public Task ResetPresetStateAfterApplyAsync() => _ipc.SendCommandAsync("Reset_Preset_State");

    private void ApplyFullResponse(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        var full = JsonSerializer.Deserialize(json, IpcJsonContext.Default.PresetArray);
        if (full != null) { lock (_lock) _cache = full; }
        PresetsUpdated?.Invoke();
    }

    public void Dispose() => _ipc.OnEvent -= OnIpcEvent;
}