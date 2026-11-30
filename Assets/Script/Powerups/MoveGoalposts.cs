using UnityEngine;

/// <summary>
/// Moves each goal into one of three slots along the end wall (Bottom, Middle,
/// Top). The wall piece in the new slot slides into the slot the goal left.
/// The red goal takes the mirror slot of the blue goal.
///
/// Each Apply picks a slot that differs from the current one. Revert slides
/// the goals and walls back to where they were at Start.
/// </summary>
public class MoveGoalposts : Powerup
{
    [Header("Blue end")]
    public Transform blueGoal;
    public Transform blueWallTop;
    public Transform blueWallBottom;

    [Header("Red end")]
    public Transform redGoal;
    public Transform redWallTop;
    public Transform redWallBottom;

    [Header("Motion")]
    [Tooltip("Metres per second.")]
    public float speed = 6f;

    enum Slot { Bottom = 0, Middle = 1, Top = 2 }

    // One end of the table: the goal, two wall pieces and three slots on world X.
    class End
    {
        public Transform goal, wallTop, wallBottom;
        public float[] slotX = new float[3];
        public Transform[] wallAt = new Transform[3]; // which wall is in which slot (null = the goal)
        public Vector3 goalHome, wallTopHome, wallBottomHome;

        public bool Valid => goal != null && wallTop != null && wallBottom != null;

        public void Init()
        {
            goalHome = goal.position;
            wallTopHome = wallTop.position;
            wallBottomHome = wallBottom.position;

            slotX[(int)Slot.Bottom] = wallBottom.position.x;
            slotX[(int)Slot.Middle] = goal.position.x;
            slotX[(int)Slot.Top] = wallTop.position.x;
            ResetSlots();
        }

        public void ResetSlots()
        {
            wallAt[(int)Slot.Bottom] = wallBottom;
            wallAt[(int)Slot.Middle] = null;
            wallAt[(int)Slot.Top] = wallTop;
        }
    }

    End blue, red;
    Slot blueSlot = Slot.Middle;
    bool ready;

    void Start()
    {
        blue = new End { goal = blueGoal, wallTop = blueWallTop, wallBottom = blueWallBottom };
        red = new End { goal = redGoal, wallTop = redWallTop, wallBottom = redWallBottom };

        if (!blue.Valid || !red.Valid)
        {
            Debug.LogError($"{name}: MoveGoalposts needs both goals and all four wall pieces. It is disabled.", this);
            enabled = false;
            return;
        }

        blue.Init();
        red.Init();
        ready = true;
    }

    public override bool CanApply => ready;

    protected override void OnApply()
    {
        // Any slot except the current one.
        Slot next = (Slot)(((int)blueSlot + Random.Range(1, 3)) % 3);
        Debug.Log($"Move Goalposts → Blue {next}, Red {Mirror(next)}");

        MoveGoal(blue, blueSlot, next);
        MoveGoal(red, Mirror(blueSlot), Mirror(next));
        blueSlot = next;
    }

    protected override void OnRevert()
    {
        if (!ready) return;
        foreach (End end in new[] { blue, red })
        {
            Glide(end.goal, end.goalHome, speed, local: false);
            Glide(end.wallTop, end.wallTopHome, speed, local: false);
            Glide(end.wallBottom, end.wallBottomHome, speed, local: false);
            end.ResetSlots();
        }
        blueSlot = Slot.Middle;
    }

    void MoveGoal(End end, Slot from, Slot to)
    {
        Transform wall = end.wallAt[(int)to];
        end.wallAt[(int)from] = wall;
        end.wallAt[(int)to] = null;

        Glide(end.goal, WithX(end.goal.position, end.slotX[(int)to]), speed, local: false);
        Glide(wall, WithX(wall.position, end.slotX[(int)from]), speed, local: false);
    }

    static Slot Mirror(Slot slot) => (Slot)(2 - (int)slot);

    static Vector3 WithX(Vector3 v, float x) { v.x = x; return v; }
}
