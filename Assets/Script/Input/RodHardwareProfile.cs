using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Which Arduino drives which rod. Each Arduino sends its name in every line
/// (Hardware/README.md), so the USB socket does not matter.
/// The direction boxes also work during play, and stay after it.
/// </summary>
[CreateAssetMenu(fileName = "RodBoards", menuName = "FoolsBall/Rod Boards")]
public class RodHardwareProfile : ScriptableObject
{
    [System.Serializable]
    public class Board
    {
        [Tooltip("The name that the Arduino sends (ROD_NAME in its sketch).")]
        public string name;
        [Tooltip("Matches FoosballController.rodId.")]
        public int rodId;
        [Tooltip("Tick when the rod in the game slides the wrong way.")]
        public bool invertSlide;
        [Tooltip("Tick when the rod in the game spins the wrong way.")]
        public bool invertRotation;
    }

    public List<Board> boards = new List<Board>
    {
        new Board { name = "B1", rodId = 1, invertRotation = true },
        new Board { name = "B2", rodId = 4, invertRotation = true },
        new Board { name = "R1", rodId = 0, invertSlide = true },
        new Board { name = "R2", rodId = 3, invertSlide = true },
    };
}
