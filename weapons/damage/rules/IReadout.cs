namespace NavalWargame.Weapons.Damage.Rules;

/// <summary>
/// A settings Resource that can describe what its numbers do. The Tuning screen shows the text under the file's
/// header and refreshes it after every change, so the designer sees radii, hits to sink and so on while tuning.
/// </summary>
public interface IReadout
{
    string Readout();
}
