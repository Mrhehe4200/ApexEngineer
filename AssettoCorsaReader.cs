using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;

namespace ApexEngineer;

internal sealed class AssettoCorsaReader : IDisposable
{
    private MemoryMappedFile? _physicsMap, _graphicsMap, _staticMap;
    private MemoryMappedViewAccessor? _physics, _graphics, _static;

    public bool IsConnected => _physics is not null && _graphics is not null && _static is not null;

    public bool TryRead(out AcTelemetry data, out string message)
    {
        data = default;
        message = "Waiting for Assetto Corsa shared memory…";
        try
        {
            if (!IsConnected && !Connect()) return false;
            _physics!.Read(0, out AcPhysics physics);
            _graphics!.Read(0, out AcGraphics graphics);
            var bytes = new byte[588];
            var read = _static!.ReadArray(0, bytes, 0, bytes.Length);
            if (read < bytes.Length)
            {
                message = "Assetto Corsa shared memory opened, but car information is incomplete.";
                return false;
            }

            var car = ReadWideString(bytes, 68, 33);
            var track = ReadWideString(bytes, 134, 33);
            var layout = ReadWideString(bytes, 522, 33);
            var trackLength = _static.ReadSingle(518);
            data = new AcTelemetry(
                physics.PacketId, physics.Gas, physics.Brake, physics.Clutch, physics.SteerAngle,
                physics.SpeedKmh, physics.Gear, physics.Rpms, graphics.Status, graphics.CompletedLaps,
                graphics.CurrentTimeMs, graphics.LastTimeMs, graphics.BestTimeMs,
                graphics.NormalizedCarPosition, physics.PerformanceMeter, car, track, layout,
                trackLength, graphics.CarX, graphics.CarZ, physics.Fuel, physics.TirePressureFL, physics.TirePressureFR, physics.TirePressureRL, physics.TirePressureRR,
                physics.CamberFL, physics.CamberFR, physics.CamberRL, physics.CamberRR,
                physics.RideHeightFront, physics.RideHeightRear, physics.BrakeBias, physics.EngineBrake);
            message = graphics.Status == 2 ? "Assetto Corsa · live telemetry" : "Assetto Corsa connected · not currently driving";
            return physics.PacketId > 0;
        }
        catch (FileNotFoundException)
        {
            Disconnect();
            message = "Assetto Corsa found, but its shared-memory pages are unavailable. Enable ‘Use Shared Memory’ in AC’s settings.";
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or ObjectDisposedException)
        {
            Disconnect();
            message = $"Could not read Assetto Corsa telemetry ({ex.GetType().Name}). Check AC shared-memory settings and try again.";
            return false;
        }
    }

    private bool Connect()
    {
        Disconnect();
        _physicsMap = MemoryMappedFile.OpenExisting("Local\\acpmf_physics", MemoryMappedFileRights.Read);
        _graphicsMap = MemoryMappedFile.OpenExisting("Local\\acpmf_graphics", MemoryMappedFileRights.Read);
        _staticMap = MemoryMappedFile.OpenExisting("Local\\acpmf_static", MemoryMappedFileRights.Read);
        _physics = _physicsMap.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        _graphics = _graphicsMap.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        _static = _staticMap.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        return true;
    }

    private static string ReadWideString(byte[] bytes, int offset, int charCount) =>
        Encoding.Unicode.GetString(bytes, offset, charCount * 2).TrimEnd('\0').Trim();

    private void Disconnect()
    {
        _physics?.Dispose(); _graphics?.Dispose(); _static?.Dispose();
        _physicsMap?.Dispose(); _graphicsMap?.Dispose(); _staticMap?.Dispose();
        _physics = null; _graphics = null; _static = null;
        _physicsMap = null; _graphicsMap = null; _staticMap = null;
    }

    public void Dispose() => Disconnect();

    [StructLayout(LayoutKind.Explicit, Pack = 4, Size = 584)]
    private struct AcPhysics
    {
        [FieldOffset(0)] public int PacketId;
        [FieldOffset(4)] public float Gas;
        [FieldOffset(8)] public float Brake;
        [FieldOffset(16)] public int Gear;
        [FieldOffset(20)] public int Rpms;
        [FieldOffset(24)] public float SteerAngle;
        [FieldOffset(28)] public float SpeedKmh;
        [FieldOffset(12)] public float Fuel;
        [FieldOffset(88)] public float TirePressureFL;
        [FieldOffset(92)] public float TirePressureFR;
        [FieldOffset(96)] public float TirePressureRL;
        [FieldOffset(100)] public float TirePressureRR;
        [FieldOffset(168)] public float CamberFL;
        [FieldOffset(172)] public float CamberFR;
        [FieldOffset(176)] public float CamberRL;
        [FieldOffset(180)] public float CamberRR;
        [FieldOffset(268)] public float RideHeightFront;
        [FieldOffset(272)] public float RideHeightRear;
        [FieldOffset(312)] public float PerformanceMeter;
        [FieldOffset(316)] public int EngineBrake;
        [FieldOffset(568)] public float BrakeBias;
        // In the AC 1.10+ physics page this follows BrakeTemp[4] at offset 348.
        [FieldOffset(364)] public float Clutch;
    }

    [StructLayout(LayoutKind.Explicit, Pack = 4, Size = 270)]
    private struct AcGraphics
    {
        [FieldOffset(4)] public int Status;
        [FieldOffset(132)] public int CompletedLaps;
        [FieldOffset(140)] public int CurrentTimeMs;
        [FieldOffset(144)] public int LastTimeMs;
        [FieldOffset(148)] public int BestTimeMs;
        [FieldOffset(246)] public float NormalizedCarPosition;
        [FieldOffset(250)] public float CarX;
        [FieldOffset(258)] public float CarZ;
    }
}

internal readonly record struct AcTelemetry(
    int PacketId, float Throttle, float Brake, float Clutch, float SteeringInput,
    float SpeedKmh, int Gear, int Rpm, int SessionStatus, int CompletedLaps,
    int CurrentTimeMs, int LastTimeMs, int BestTimeMs, float TrackPosition, float DeltaSeconds,
    string CarName, string TrackName, string LayoutName, float TrackLengthMeters, float CarX, float CarZ,
    float Fuel, float TirePressureFL, float TirePressureFR, float TirePressureRL, float TirePressureRR,
    float CamberFL, float CamberFR, float CamberRL, float CamberRR,
    float RideHeightFrontMeters, float RideHeightRearMeters, float BrakeBias, int EngineBrake);

