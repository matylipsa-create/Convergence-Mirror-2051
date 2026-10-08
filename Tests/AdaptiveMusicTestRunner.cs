using Godot;

namespace ConquerOfDarkness;

public partial class AdaptiveMusicTestRunner : Node
{
    private int _failures;
    private int _cases;

    public override void _Ready()
    {
        MusicMood[] moods =
        {
            MusicMood.Ominous,
            MusicMood.Pursuit,
            MusicMood.Combat,
            MusicMood.Inferno,
            MusicMood.LastEmber
        };

        AdaptiveMusicRole[] roles =
        {
            AdaptiveMusicRole.Foundation,
            AdaptiveMusicRole.Ostinato,
            AdaptiveMusicRole.Motif,
            AdaptiveMusicRole.Percussion
        };

        foreach (MusicMood mood in moods)
        {
            int tempo = MidiGenerator.GetTempo(mood);
            Assert(tempo is >= 60 and <= 180, $"{mood} has an invalid tempo: {tempo}.");

            foreach (AdaptiveMusicRole role in roles)
            {
                bool generatedNote = false;
                for (int step = 0; step < 64; step++)
                {
                    if (!MidiGenerator.TryGenerate(mood, role, step, 0.9f, out MidiNoteEvent note))
                    {
                        continue;
                    }

                    generatedNote = true;
                    Assert(note.Note is >= 0 and <= 127, $"{mood}/{role} generated an invalid MIDI note.");
                    Assert(note.Velocity is > 0.0f and <= 1.0f, $"{mood}/{role} generated invalid velocity.");
                    Assert(note.Duration > 0.0f, $"{mood}/{role} generated a non-positive note duration.");
                }

                Assert(generatedNote, $"{mood}/{role} generated no notes across four bars.");
            }
        }

        MusicDirector director = GetNode<MusicDirector>(
            "/root/Orchestrator/MusicManager/MusicDirector");
        Assert(director.HasNode("SynthEngine"), "MusicDirector did not create its synth engine.");
        foreach (AdaptiveMusicRole role in roles)
        {
            Assert(director.HasNode($"{role}Layer"), $"MusicDirector is missing the {role} layer.");
        }

        foreach (MusicMood mood in moods)
        {
            director.SetMood(mood);
            Assert(director.CurrentMood == mood, $"MusicDirector did not accept mood {mood}.");
        }

        director.ClearMoodOverride();
        director.NotifyGambitAction("cover");
        Assert(director.CurrentMood == MusicMood.Pursuit, "Cover did not select the Pursuit mood.");
        director.NotifyGambitAction("heal");
        Assert(director.CurrentMood == MusicMood.Ominous, "Heal did not select the Ominous mood.");
        director.NotifyGambitAction("grenade");
        Assert(director.CurrentMood == MusicMood.Combat, "Grenade did not select the Combat mood.");
        director.NotifyGambitAction("star_gate");
        Assert(director.CurrentMood == MusicMood.LastEmber, "StarGate did not select the LastEmber mood.");

        GD.Print($"Adaptive music tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases={_cases}.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Assert(bool condition, string message)
    {
        _cases++;
        if (condition)
        {
            return;
        }

        _failures++;
        GD.PushError(message);
    }
}
