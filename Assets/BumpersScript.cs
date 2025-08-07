using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using KModkit;
using Rnd = UnityEngine.Random;

public class BumpersScript : MonoBehaviour
{
    static int _moduleIdCounter = 1;
    int _moduleID = 0;

    public KMBombModule Module;
    public KMBombInfo Bomb;
    public KMAudio Audio;
    public KMColorblindMode Colourblind;
    public KMSelectable[] Bumpers;
    public GameObject[] Launchers;
    public GameObject[] Faces;
    public MeshRenderer[] Lamps;
    public SpriteRenderer[] Glows;
    public Material[] LampMats;
    public MeshRenderer[] CapBits;
    public MeshRenderer[] Bases;

    public MeshRenderer[] StageLamps;
    public SpriteRenderer[] StageGlows;
    public Material[] StageLampMats;

    public TextMesh[] ColourblindTexts;

    private struct LampState
    {
        public bool Status { get; private set; }
        public int LampColour { get; private set; }

        public LampState(bool status, int lampColour)
        {
            Status = status;
            LampColour = lampColour;
        }
    }

    private static readonly int[][] Adjacencies = new int[][]
    {
        new[] { 1, 2, 3 },
        new[] { 0, 3, 4 },
        new[] { 0, 3, 5, 6 },
        new[] { 0, 1, 4, 7, 6, 2 },
        new[] { 1, 3, 7, 8 },
        new[] { 2, 6, 9 },
        new[] { 2, 3, 7, 10, 9, 5 },
        new[] { 3, 4, 8, 11, 10, 6 },
        new[] { 4, 7, 11 },
        new[] { 5, 6, 10, 12 },
        new[] { 6, 7, 11, 13, 12, 9 },
        new[] { 7, 8, 10, 13 },
        new[] { 9, 10, 13 },
        new[] { 10, 11, 12 }
    };

    private KMAudio.KMAudioRef Sound;
    private Coroutine[] LauncherAnimCoroutines;
    private List<List<LampState>> AllLampStates = new List<List<LampState>>();
    private const int NoOfColours = 6;
    private bool CannotPress = true;
    private bool Solved;
    private bool IsColourblindActive;
    private string[] LogColours = new[] { "red", "yellow", "green", "cyan", "blue", "magenta" };
    private string[] ColourblindColours = new[] { "R", "Y", "G", "C", "B", "M" };

    private int PressIx;
    private List<int> ExpectedPresses = new List<int>();

    void Awake()
    {
        _moduleID = _moduleIdCounter++;
        IsColourblindActive = Colourblind.ColorblindModeActive;
        LauncherAnimCoroutines = new Coroutine[Bumpers.Length];

        AllLampStates.Add(new List<LampState>());
        for (int i = 0; i < Bumpers.Length; i++)
        {
            int x = i;
            Bumpers[x].OnInteract += delegate { if (!CannotPress) BumperPress(x); else if (CannotPress && Solved && x == 7) { Audio.PlaySoundAtTransform("8", Bumpers[x].transform); Bumpers[x].AddInteractionPunch(5); } return false; };
            Faces[x].transform.localPosition = new Vector3(Faces[x].transform.localPosition.x, Faces[x].transform.localPosition.y, 0.0125f);
            AllLampStates[0].Add(new LampState(Rnd.Range(0, 2) == 0, Rnd.Range(0, NoOfColours)));
            for (int j = 0; j < 2; j++)
                CapBits[(x * 2) + j].material.color = Color.HSVToRGB(AllLampStates[0][x].LampColour / (NoOfColours * 1f), 143f / 255, 118f / 255);
            Bases[x].material.color = Color.HSVToRGB(AllLampStates[0][x].LampColour / (NoOfColours * 1f), 128f / 255, 56f / 255);
            UnlightLamp(x);

            if (!IsColourblindActive)
                ColourblindTexts[x].transform.localScale = Vector3.zero;
            else
                ColourblindTexts[x].text = ColourblindColours[AllLampStates[0][x].LampColour];
        }
        for (int i = 0; i < StageLamps.Length; i++)
            UnlightStageLamp(i);
        Module.OnActivate += delegate { StartCoroutine(IntroAnim()); };

        Debug.LogFormat("[Bumpers #{0}] The bumper colours are {1} in reading order.", _moduleID, AllLampStates[0].Select(x => LogColours[x.LampColour]).Join(", "));
        Debug.LogFormat("[Bumpers #{0}] The bumper LEDs are {1} in reading order.", _moduleID, AllLampStates[0].Select(x => x.Status ? "on" : "off").Join(", "));
    }

    // Use this for initialization
    void Start()
    {
        var sn = Bomb.GetSerialNumber().ToUpperInvariant();
        var allValid = FindValidBumpers(AllLampStates.Last());
        for (int i = 0; i < sn.Length; i++)
        {
            var inverted = allValid.Select((x, _ix) => AllLampStates[i][_ix].Status ^ x).ToList();
            var converted = Enumerable.Range(0, inverted.Count()).Where(x => inverted[x]).ToArray();

            Debug.LogFormat("[Bumpers #{0}] Stage {1}: Using the LEDs, the valid bumpers are {2} in reading order.", _moduleID, i + 1, converted.Select(x => x + 1).ToArray().Join(", "));

            var currentChar = sn[i];
            var ix = 0;

            if ("0123456789".Contains(currentChar))
                ix = int.Parse(currentChar.ToString()) + 1;
            else if ("AEIOU".Contains(currentChar))
                ix = i + 1;
            else if ("BGKRY".Contains(currentChar))
            {
                ix = Bomb.GetBatteryCount();
                if (ix == 0) ix = 8;
            }
            else if ("CLMS".Contains(currentChar))
            {
                ix = Bomb.GetIndicators().Count();
                if (ix == 0) ix = 9;
            }
            else if ("DHTV".Contains(currentChar))
            {
                ix = Bomb.GetPortPlateCount();
                if (ix == 0) ix = 10;
            }
            else if ("FNPW".Contains(currentChar))
            {
                ix = Bomb.GetPorts().Count();
                if (ix == 0) ix = 11;
            }
            else
            {
                if (currentChar == 'J') ix = 10;
                else if (currentChar == 'Q') ix = 17;
                else if (currentChar == 'X') ix = 24;
                else ix = 26;
            }

            var ixLog = ix;
            var litCount = AllLampStates.Last().Count(x => x.Status);
            ix += litCount;
            Debug.LogFormat("[Bumpers #{0}] N = {1} + {2} = {3}.", _moduleID, ixLog, litCount, ix);

            ExpectedPresses.Add(converted[(ix - 1) % converted.Length]);
            Debug.LogFormat("[Bumpers #{0}] Therefore, bumper {1} must be activated.", _moduleID, ExpectedPresses.Last() + 1);

            AllLampStates.Add(AllLampStates.Last().ToList());

            var candidates = Adjacencies[ExpectedPresses.Last()];
            var randomChanges = new List<bool>();
            for (int j = 0; j < candidates.Length; j++)
                randomChanges.Add(Rnd.Range(0, 5) > 1);
            if (randomChanges.All(x => !x))
                randomChanges[Rnd.Range(0, randomChanges.Count())] = true;

            for (int j = 0; j < candidates.Length; j++)
                AllLampStates.Last()[candidates[j]] = new LampState(randomChanges[j] ^ AllLampStates.Last()[candidates[j]].Status, AllLampStates.Last()[candidates[j]].LampColour);

            if (i + 1 < sn.Length)
                Debug.LogFormat("[Bumpers #{0}] Consequently, the bumper LEDs are now {1} in reading order.", _moduleID, AllLampStates.Last().Select(x => x.Status ? "on" : "off").Join(", "));
        }

        Debug.LogFormat("[Bumpers #{0}] In summary, activate bumpers {1}.", _moduleID, ExpectedPresses.Select(x => x + 1).Join(", "));
    }

    private List<bool> FindValidBumpers(List<LampState> states)
    {
        var valid = new List<bool>();
        for (int i = 0; i < states.Count(); i++)
        {
            var isValid = false;
            var neighbours = Adjacencies[i];
            if (i == 0 || i == 1 || i == 5 || i == 8 || i == 12 || i == 13)
                isValid = neighbours.Any(x => states[x].LampColour == states[i].LampColour);
            else if (i == 2 || i == 4 || i == 9 || i == 11)
            {
                var seen = new HashSet<int>();
                isValid = neighbours.All(x => seen.Add(states[x].LampColour));
            }
            else if (i == 3 || i == 6 || i == 7 || i == 10)
                isValid = neighbours.Where((x, ix) => states[x].LampColour == states[neighbours[(ix + 1) % neighbours.Length]].LampColour).Count() > 0;

            valid.Add(isValid);
        }

        Debug.LogFormat("[Bumpers #{0}] Ignoring the bumper LEDs, the valid bumpers are {1} in reading order.", _moduleID, Enumerable.Range(0, valid.Count()).Where(x => valid[x]).Select(x => x + 1).ToArray().Join(", "));
        return valid;
    }

    void UnlightLamp(int pos)
    {
        Lamps[pos].material = LampMats[0];
        Lamps[pos].material.color = Color.HSVToRGB(AllLampStates[PressIx][pos].LampColour / (NoOfColours * 1f), 1, 0.25f);
        Glows[pos].gameObject.SetActive(false);
        ColourblindTexts[pos].color = Color.white;
    }

    void LightLamp(int pos)
    {
        Lamps[pos].material = LampMats[1];
        Lamps[pos].material.color = Color.HSVToRGB(AllLampStates[PressIx][pos].LampColour / (NoOfColours * 1f), 1, 1);
        Glows[pos].gameObject.SetActive(true);
        Glows[pos].color = Color.HSVToRGB(AllLampStates[PressIx][pos].LampColour / (NoOfColours * 1f), 3f / 4, 1);
        ColourblindTexts[pos].color = Color.black;
    }

    void UnlightStageLamp(int pos)
    {
        StageLamps[pos].material = StageLampMats[0];
        StageLamps[pos].material.color = Color.HSVToRGB(1f / 3f, 1, 0.25f);
        StageGlows[pos].gameObject.SetActive(false);
    }

    void LightStageLamp(int pos)
    {
        StageLamps[pos].material = StageLampMats[1];
        StageLamps[pos].material.color = Color.HSVToRGB(1f / 3f, 1, 1);
        StageGlows[pos].gameObject.SetActive(true);
        StageGlows[pos].color = Color.HSVToRGB(1f / 3f, 1, 0.75f);
    }

    void BumperPress(int pos)
    {
        Bumpers[pos].AddInteractionPunch(1.5f);
        if (LauncherAnimCoroutines[pos] != null)
            StopCoroutine(LauncherAnimCoroutines[pos]);
        LauncherAnimCoroutines[pos] = StartCoroutine(LauncherAnim(pos));
        if (Sound != null)
            Sound.StopSound();
        Sound = Audio.HandlePlaySoundAtTransformWithRef("bumper", Bumpers[pos].transform, false);

        if (!Solved)
        {
            if (pos == ExpectedPresses[PressIx])
            {
                LightStageLamp(PressIx);
                PressIx++;
                if (PressIx >= 6)
                {
                    Debug.LogFormat("[Bumpers #{0}] Stage {1}: You pressed bumper {2}, which was correct. Module solved!", _moduleID, PressIx, pos + 1);
                    Module.HandlePass();
                    Solved = true;
                    CannotPress = true;
                    Audio.PlaySoundAtTransform("solve", transform);
                    StartCoroutine(SolveAnim());
                }
                else
                {
                    Debug.LogFormat("[Bumpers #{0}] Stage {1}: You pressed bumper {2}, which was correct.", _moduleID, PressIx, pos + 1);
                    for (int i = 0; i < AllLampStates[PressIx].Count(); i++)
                    {
                        if (AllLampStates[PressIx][i].Status)
                            LightLamp(i);
                        else
                            UnlightLamp(i);
                    }
                    Audio.PlaySoundAtTransform("stage", transform);
                }
            }
            else
            {
                Debug.LogFormat("[Bumpers #{0}] Stage {1}: You pressed bumper {2}, which was incorrect. Strike!", _moduleID, PressIx + 1, pos + 1);
                Module.HandleStrike();
            }
        }
    }

    private IEnumerator IntroAnim(float duration = 0.075f, float interval = 0.025f)
    {
        var order = new[] { 0, 1, 4, 8, 11, 13, 12, 9, 5, 2, 3, 7, 10, 6 };
        for (int i = 0; i < Faces.Length; i++)
        {
            Audio.PlaySoundAtTransform("set", Bumpers[order[i]].transform);
            if (AllLampStates[0][order[i]].Status)
                LightLamp(order[i]);
            float timer = 0;
            while (timer < duration)
            {
                yield return null;
                timer += Time.deltaTime;
                Faces[order[i]].transform.localPosition = new Vector3(Faces[order[i]].transform.localPosition.x, Faces[order[i]].transform.localPosition.y, Easing.InSine(timer, 0.0125f, 0.0225f, duration));
            }
            Faces[order[i]].transform.localPosition = new Vector3(Faces[order[i]].transform.localPosition.x, Faces[order[i]].transform.localPosition.y, 0.0225f);
            timer = 0;
            while (timer < interval)
            {
                yield return null;
                timer += Time.deltaTime;
            }
        }
        CannotPress = false;
    }

    private IEnumerator SolveAnim(float duration = 0.075f, float interval = 0.025f)
    {
        var order = new[] { 0, 1, 4, 8, 11, 13, 12, 9, 5, 2, 3, 7, 10, 6 };
        var g = new[] { 0, 1, 2, 5, 7, 9, 11, 12, 13 };
        yield return new WaitForSeconds(0.25f);
        for (int i = 0; i < Faces.Length; i++)
        {
            Audio.PlaySoundAtTransform("set", Bumpers[order[i]].transform);
            UnlightLamp(order[i]);
            float timer = 0;
            while (timer < duration)
            {
                yield return null;
                timer += Time.deltaTime;
                Faces[order[i]].transform.localPosition = new Vector3(Faces[order[i]].transform.localPosition.x, Faces[order[i]].transform.localPosition.y, Easing.InSine(timer, 0.0225f, 0.0125f, duration));
            }
            Faces[order[i]].transform.localPosition = new Vector3(Faces[order[i]].transform.localPosition.x, Faces[order[i]].transform.localPosition.y, 0.0125f);
            timer = 0;
            while (timer < interval)
            {
                yield return null;
                timer += Time.deltaTime;
            }
        }
        yield return new WaitForSeconds(0.25f);
        Audio.PlaySoundAtTransform("solve ding", transform);
        for (int i = 0; i < Faces.Length; i++)
        {
            if (g.Contains(i))
                LightLamp(i);
            else
                UnlightLamp(i);
        }
        yield return new WaitForSeconds(0.25f);
        for (int i = 0; i < Faces.Length; i++)
            UnlightLamp(i);
        yield return new WaitForSeconds(0.25f);
        Audio.PlaySoundAtTransform("solve ding", transform);
        for (int i = 0; i < Faces.Length; i++)
        {
            if (g.Contains(i))
                LightLamp(i);
            else
                UnlightLamp(i);
        }
        yield return new WaitForSeconds(0.25f);
        for (int i = 0; i < Faces.Length; i++)
            UnlightLamp(i);
    }

    private IEnumerator LauncherAnim(int pos, float durationDown = 0.015f, float durationUp = 0.1f, float top = -0.0055f, float bottom = -0.012f)
    {
        Launchers[pos].transform.localPosition = new Vector3(Launchers[pos].transform.localPosition.x, Launchers[pos].transform.localPosition.y, top);
        float timer = 0;
        while (timer < durationDown)
        {
            yield return null;
            timer += Time.deltaTime;
            Launchers[pos].transform.localPosition = new Vector3(Launchers[pos].transform.localPosition.x, Launchers[pos].transform.localPosition.y, Easing.InSine(timer, top, bottom, durationDown));
        }
        Launchers[pos].transform.localPosition = new Vector3(Launchers[pos].transform.localPosition.x, Launchers[pos].transform.localPosition.y, bottom);
        timer = 0;
        while (timer < durationUp)
        {
            yield return null;
            timer += Time.deltaTime;
            Launchers[pos].transform.localPosition = new Vector3(Launchers[pos].transform.localPosition.x, Launchers[pos].transform.localPosition.y, Easing.InCubic(timer, bottom, top, durationUp));
        }
        Launchers[pos].transform.localPosition = new Vector3(Launchers[pos].transform.localPosition.x, Launchers[pos].transform.localPosition.y, top);
    }

#pragma warning disable 414
    private string TwitchHelpMessage = "Use '!{0} 8' to activate the 8th bumper in reading order (bumpers are numbered 1-14). Use '!{0} colo(u)rblind' to toggle colourblind mode.";
#pragma warning restore 414

    IEnumerator ProcessTwitchCommand(string command)
    {
        command = command.ToLowerInvariant();
        var validCmds = new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "colourblind", "colorblind" };

        if (!validCmds.Contains(command))
        {
            yield return "sendtochaterror Invalid command.";
            yield break;
        }

        if (command == "colourblind" || command == "colorblind")
        {
            yield return null;

            IsColourblindActive = !IsColourblindActive;
            for (int i = 0; i < AllLampStates[PressIx].Count(); i++)
            {
                if (IsColourblindActive)
                    ColourblindTexts[i].transform.localScale = Vector3.one;
                else
                    ColourblindTexts[i].transform.localScale = Vector3.zero;
                if (AllLampStates[PressIx][i].Status)
                    LightLamp(i);
                else
                    UnlightLamp(i);
            }
            yield break;
        }

        yield return null;
        Bumpers[int.Parse(command) - 1].OnInteract();
    }

    IEnumerator TwitchHandleForcedSolve()
    {
        yield return null;
        while (!Solved)
        {
            Bumpers[ExpectedPresses[PressIx]].OnInteract();
            yield return null;
        }
    }
}
