namespace TrackSim;

internal class SensorData
{
    public float Left { get; set; }             // -85°
    public float FrontLeftOuter { get; set; }   // -50°
    public float FrontLeftInner { get; set; }   // -22°
    public float Front { get; set; }            //   0°
    public float FrontRightInner { get; set; }  // +22°
    public float FrontRightOuter { get; set; }  // +50°
    public float Right { get; set; }            // +85°
}
