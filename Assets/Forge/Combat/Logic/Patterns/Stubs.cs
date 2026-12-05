// Forge.Combat.Logic: patterns NOT PORTED. There are none: all seventeen of "The Maw: combat patterns" have a behaviour. The four
// that were data only here (Under the Floor, False Plant, Hanging Drop, Cloak Stalk) are in Batch3.cs, with what they waited for:
// a guest spine laid out with a depth per point (Guest.Pts, PatternRunner.Hang3), marks raised off the floor (MarkList.Lift, Dome),
// the tower (CombatSession.TowerUp, ICombatStage.SetTower) and plants that can be shaken (CombatSession.Plants, Plants.cs).
//
// A pattern that is still waiting for something would be defined here as data only: PatternDef.Make null and Needs saying what
// for. CombatSession.Start passes such a pattern over and CombatArena says why.
namespace Forge.Combat
{
    public static partial class Patterns
    {
    }
}
