using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Tâche TNT 1-back, reprise du pré-test (tnt_1back_pretest.py) :
    ///  - chaque essai : un calcul "a + b" affiché 2 s, puis une croix 1 s (3 s par essai, 60 s par bloc) ;
    ///  - le participant appuie (gâchette ou A, manette droite) uniquement si le résultat est identique
    ///    à celui du calcul précédent : 6 cibles sur 20, jamais deux de suite ;
    ///  - seuls les appuis pendant les 2 s du calcul comptent ; un appui pendant la croix est noté "late" ;
    ///  - après chaque bloc, 30 s de repos "00 + 00" ; les 5 blocs s'enchaînent sans interruption ;
    ///  - 1 bloc d'entraînement sans son au début, avec score (X : continuer, clic stick gauche / E : refaire).
    /// Issues : hit, miss, false_alarm, correct_rejection.
    /// </summary>
    public class CognitiveTask : MonoBehaviour
    {
        StudyConfig cfg;
        DataSession data;
        TaskDisplay display;
        StimulusController stim;
        System.Random rng;
        public bool Finished { get; private set; }

        struct Calc { public int a, b, result; public char op; public bool isTarget; public string Text => $"{a} {op} {b}"; }

        public void Init(StudyConfig cfg, DataSession data, TaskDisplay display, StimulusController stim, int seed)
        {
            this.cfg = cfg; this.data = data; this.display = display; this.stim = stim;
            rng = new System.Random(seed);
        }

        public IEnumerator Run()
        {
            // --- consignes
            StudyState.Phase = "instructions"; StudyState.Block = 0; StudyState.Task = "none";
            display.Show("Des calculs vont s'afficher.\nAppuyez sur la gâchette droite\nUNIQUEMENT si le résultat est\nidentique à celui du calcul précédent.",
                         0.6f, "En attente de l'expérimentateur");
            display.Hints(new ControllerHints.Hint(StudyAction.Yes, "même résultat"));
            yield return WaitAction(StudyAction.Next);
            display.Hints();

            // --- entraînement (sans son), refaisable
            if (cfg.trainingBlock)
            {
                while (true)
                {
                    var score = new Score();
                    yield return RunBlock(0, false, true, score);
                    StudyState.Phase = "training_score";
                    data.Event("training_score", 0, $"hits={score.hits};misses={score.misses};false_alarms={score.falseAlarms};targets={score.targets}");
                    display.Show($"Entraînement terminé\n\nCibles détectées : {score.hits} / {score.targets}\nOublis : {score.misses}\nFausses alarmes : {score.falseAlarms}",
                                 0.6f);
                    display.Hints(new ControllerHints.Hint(StudyAction.Next, "continuer"), new ControllerHints.Hint(StudyAction.Redo, "clic : refaire"));
                    bool redo = false;
                    yield return null;
                    while (true)
                    {
                        if (StudyInput.Instance.Down(StudyAction.Next)) break;
                        if (StudyInput.Instance.Down(StudyAction.Redo)) { redo = true; break; }
                        yield return null;
                    }
                    display.Hints();
                    if (!redo) break;
                    data.Event("training_redo", 0);
                }
                display.Show("La tâche va commencer.", 0.3f, "En attente de l'expérimentateur");
                yield return WaitAction(StudyAction.Next);
            }

            StudyState.Phase = "countdown";
            for (int c = 3; c >= 1; c--) { display.Show(c.ToString(), 0.4f); yield return Wait(1.0); }

            // --- 5 blocs enchaînés
            for (int b = 1; b <= cfg.blockCount; b++)
            {
                bool hasStim = stim != null && stim.BlockHasStimuli(b);
                yield return RunBlock(b, hasStim, false, new Score());
            }
            StudyState.Phase = "end";
            StudyState.Block = 0;
            StudyState.Task = "none";
            Finished = true;
        }

        class Score { public int hits, misses, falseAlarms, correctRejections, targets, trials, rtN; public double rtSum, stimOnset = double.NaN; }

        IEnumerator RunBlock(int block, bool hasStim, bool training, Score score)
        {
            var calcs = BuildBlock(cfg.trialsPerBlock, cfg.targetsPerBlock);
            StudyState.Phase = training ? "training" : "trials";
            StudyState.Block = block;
            StudyState.BlockHasStimuli = hasStim;
            data.Event(training ? "training_start" : "block_start", block, $"has_stimuli={(hasStim ? 1 : 0)}");

            for (int i = 0; i < calcs.Count; i++)
            {
                StudyState.TrialInBlock = i;
                yield return RunTrial(block, hasStim, training, i, calcs[i], score);
            }
            StudyState.TrialInBlock = -1;
            data.Event(training ? "training_end" : "block_end", block);
            WriteBlockResult(block, hasStim, training, score);

            // repos "00 + 00" (aussi après l'entraînement, comme dans le pré-test)
            if (cfg.restDuration > 0)
            {
                StudyState.Phase = "rest"; StudyState.Task = "rest";
                data.Event("rest_start", block);
                display.Show("00 + 00", 0.3f);
                yield return Wait(cfg.restDuration);
                data.Event("rest_end", block);
            }
            data.FlushAll();
        }

        IEnumerator RunTrial(int block, bool hasStim, bool training, int i, Calc c, Score score)
        {
            // --- calcul
            StudyState.Task = "calc";
            display.Show(c.Text, 0.3f);
            double onset = StudyClock.Seconds;
            float stimDelay = (!training && stim != null) ? stim.OnTrialStart(block, i) : -1f;
            data.Event("calc_onset", block, $"trial={i};calc={c.Text}={c.result};target={(c.isTarget ? 1 : 0)}");
            double sinceStim = StudyState.LastStimulusOnset >= 0 ? (onset - StudyState.LastStimulusOnset) * 1000.0 : double.NaN;

            double rt = double.NaN, lateRt = double.NaN;
            while (StudyClock.Seconds - onset < cfg.calcDuration)
            {
                if (double.IsNaN(rt) && StudyInput.Instance.Down(StudyAction.Yes))
                {
                    rt = (StudyInput.Instance.LastDownTime(StudyAction.Yes) - onset) * 1000.0;
                    data.Event("response", block, $"trial={i};rt_ms={rt.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}");
                }
                yield return null;
            }

            // --- croix
            StudyState.Task = "fixation";
            display.Show("+", 0.3f);
            double fixOnset = StudyClock.Seconds;
            while (StudyClock.Seconds - fixOnset < cfg.fixationDuration)
            {
                if (double.IsNaN(lateRt) && StudyInput.Instance.Down(StudyAction.Yes))
                {
                    lateRt = (StudyInput.Instance.LastDownTime(StudyAction.Yes) - onset) * 1000.0;
                    data.Event("response_late", block, $"trial={i}");
                }
                yield return null;
            }
            double end = StudyClock.Seconds;

            bool responded = !double.IsNaN(rt);
            string outcome = c.isTarget ? (responded ? "hit" : "miss") : (responded ? "false_alarm" : "correct_rejection");
            if (score != null)
            {
                score.trials++;
                if (c.isTarget) score.targets++;
                if (outcome == "hit") { score.hits++; score.rtSum += rt; score.rtN++; }
                else if (outcome == "miss") score.misses++;
                else if (outcome == "false_alarm") score.falseAlarms++;
                else score.correctRejections++;
            }

            bool stimInTrial = StudyState.LastStimulusOnset >= onset && StudyState.LastStimulusOnset <= end;
            if (stimDelay >= 0 && onset + stimDelay <= end) stimInTrial = true;
            double stimFromTrial = double.NaN;
            if (stimInTrial)
                stimFromTrial = StudyState.LastStimulusOnset >= onset ? (StudyState.LastStimulusOnset - onset) * 1000.0 : stimDelay * 1000.0;

            var w = data.Trials;
            w.Add(data.ParticipantId).Add(data.Environment).Add(data.Condition).Add(block).Add(hasStim).Add(training)
             .Add(i).Add(c.Text).Add(StudyClock.ToUnixMs(onset), "0.###").Add(onset).Add(end)
             .Add(c.a).Add(c.op.ToString()).Add(c.b).Add(c.result).Add(c.isTarget).Add(responded).Add(rt, "0.###").Add(outcome)
             .Add(!double.IsNaN(lateRt)).Add(lateRt, "0.###")
             .Add(stimInTrial).Add(stimFromTrial, "0.###").Add(sinceStim, "0.###");
            w.EndRow();

            // récapitulatif, colonnes du pré-test (essais.csv) + phase, condition et horodatage du stimulus
            double stimOnset = stimInTrial && StudyState.LastStimulusOnset >= onset ? StudyState.LastStimulusOnset
                             : stimInTrial ? onset + stimDelay : double.NaN;
            if (score != null && !double.IsNaN(stimOnset)) score.stimOnset = stimOnset;
            var r = data.Results;
            r.Add("essai").Add(data.ParticipantId).Add(data.Phase).Add(data.Condition)
             .Add(block).Add(BlockName(block, training)).Add(training).Add(i)
             .Add(c.Text).Add(c.result).Add(c.isTarget).Add(hasStim ? stim.Description : "").Add(stimInTrial)
             .Add(StudyClock.ToUnixMs(onset), "0.0").Add(onset, "0.0000").Add(responded).Add(rt, "0.0").Add(outcome)
             .Add(double.IsNaN(stimOnset) ? double.NaN : StudyClock.ToUnixMs(stimOnset), "0.0").Add(stimOnset, "0.0000").Add(stimFromTrial, "0.0")
             .Empty().Empty().Empty().Empty().Empty().Empty().Empty();
            r.EndRow();
        }

        static string BlockName(int block, bool training) => training ? "entrainement" : $"bloc{block}";

        void WriteBlockResult(int block, bool hasStim, bool training, Score s)
        {
            if (s == null) return;
            var r = data.Results;
            r.Add("bloc").Add(data.ParticipantId).Add(data.Phase).Add(data.Condition)
             .Add(block).Add(BlockName(block, training)).Add(training).Empty()
             .Empty().Empty().Empty().Add(hasStim ? stim.Description : "").Empty()
             .Empty().Empty().Empty().Empty().Empty()
             .Add(double.IsNaN(s.stimOnset) ? double.NaN : StudyClock.ToUnixMs(s.stimOnset), "0.0").Add(s.stimOnset, "0.0000").Empty()
             .Add(s.trials).Add(s.targets).Add(s.hits).Add(s.misses).Add(s.falseAlarms).Add(s.correctRejections)
             .Add(s.rtN > 0 ? s.rtSum / s.rtN : double.NaN, "0.0");
            r.EndRow();
            r.Flush();
        }

        // ------------------------------------------------------------------ génération
        // Portage exact de tnt_logic.py (pré-test) : opérandes et résultats multiples de 5 entre 10 et 90,
        // opérations « a + b » ou « a - b » ; cible = même résultat que le calcul précédent avec une
        // opération différente ; non-cible = résultat différent ; une opération n'apparaît qu'une fois par bloc.
        // (Le tirage diffère de celui de Python : random.Random et System.Random ne donnent pas les mêmes nombres.)
        const int OperandMin = 10, OperandMax = 90, ResultMin = 10, ResultMax = 90, Step = 5;

        static List<Calc> OperationsFor(int result)
        {
            var ops = new List<Calc>();
            for (int a = OperandMin; a <= OperandMax; a += Step)
            {
                int b = result - a;
                if (b >= OperandMin && b <= OperandMax) ops.Add(new Calc { a = a, b = b, op = '+', result = result });
                b = a - result;
                if (b >= OperandMin && b <= OperandMax) ops.Add(new Calc { a = a, b = b, op = '-', result = result });
            }
            return ops;
        }

        static List<int> results;
        static List<int> Results()
        {
            if (results == null)
            {
                results = new List<int>();
                for (int r = ResultMin; r <= ResultMax; r += Step) if (OperationsFor(r).Count > 0) results.Add(r);
            }
            return results;
        }

        HashSet<int> TargetPositions(int count, int targets)
        {
            for (int attempt = 0; attempt < 10000; attempt++)
            {
                var pos = Enumerable.Range(1, count - 1).OrderBy(_ => rng.Next()).Take(targets).OrderBy(x => x).ToList();
                bool ok = true;
                for (int k = 1; k < pos.Count; k++) if (pos[k] - pos[k - 1] <= 1) { ok = false; break; }
                if (ok) return new HashSet<int>(pos);
            }
            throw new System.InvalidOperationException("Impossible de placer les cibles");
        }

        List<Calc> BuildBlock(int count, int targets)
        {
            var targetPos = TargetPositions(count, targets);
            var used = new HashSet<string>();
            var seq = new List<Calc>();
            for (int i = 0; i < count; i++)
            {
                int result;
                if (targetPos.Contains(i)) result = seq[seq.Count - 1].result;
                else
                {
                    int? prev = seq.Count > 0 ? seq[seq.Count - 1].result : (int?)null;
                    var choices = Results().Where(r => r != prev).ToList();
                    result = choices[rng.Next(choices.Count)];
                }
                var candidates = OperationsFor(result).Where(o => !used.Contains(o.Text)).ToList();
                var c = candidates[rng.Next(candidates.Count)];
                c.isTarget = targetPos.Contains(i);
                used.Add(c.Text);
                seq.Add(c);
            }
            return seq;
        }

        // ------------------------------------------------------------------ utilitaires
        IEnumerator Wait(double seconds)
        {
            double t0 = StudyClock.Seconds;
            while (StudyClock.Seconds - t0 < seconds) yield return null;
        }

        IEnumerator WaitAction(StudyAction a)
        {
            yield return null;
            while (!StudyInput.Instance.Down(a)) yield return null;
        }
    }
}
