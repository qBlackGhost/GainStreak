namespace GymApp.Core;

/// <summary>What a built-in exercise is done with. Decides the default weight step.</summary>
public enum ExerciseEquipment { Barbell, Dumbbell, Cable, Machine, Smith, Bodyweight }

/// <summary>How readily the Helper picks an exercise: staples first, then variations; advanced lifts are never picked
/// for the user.</summary>
public enum ExerciseTier { Staple = 1, Variation = 2, Advanced = 3 }

/// <summary>
/// One built-in exercise's facts and its "How to do it" lines (0.28.0, backlog 5). <paramref name="Compound"/>: moves
/// more than one joint. <paramref name="Movement"/>: exercises sharing it are near-twins, so a built workout takes one.
/// </summary>
public record ExerciseInfo(
    ExerciseEquipment Equipment, bool Compound, ExerciseTier Tier, string Movement,
    string Setup, string Avoid, string Breathe);

/// <summary>
/// App content for the built-in exercises, keyed by their seeded ids (AppDbContext), like <see cref="SplitGuides"/>.
/// Custom exercises have none. Original text, kept short so it can be read between two sets; after changing it,
/// update the review table in docs/TIPS_REVIEW.md.
/// </summary>
public static class ExerciseGuide
{
    /// <summary>The longest a Setup, Avoid or Breathe line may be.</summary>
    public const int MaxLine = 70;

    public const string Disclaimer = "Not medical advice.";

    /// <summary>The info for a built-in exercise; null for a custom one.</summary>
    public static ExerciseInfo? For(int exerciseId, bool isBuiltIn) =>
        isBuiltIn && ById.TryGetValue(exerciseId, out var info) ? info : null;

    /// <summary>A line of advice only: nothing counts down or notifies.</summary>
    public static string RestText(bool compound) => compound ? "Rest 2–3 min" : "Rest about 1 min";

    /// <summary>The rest line by the exercise's rep range (0.29.0, backlog 7): the lower the reps, the longer the rest. A
    /// custom range goes by its middle; with no range it is <see cref="RestText(bool)"/>.</summary>
    public static string RestText(bool compound, RepRange? reps)
    {
        if (reps is not { } r) return RestText(compound);
        var middle = (r.Min + r.Max) / 2.0;
        return middle switch
        {
            <= 5 => "Rest 3–5 min",
            <= 8 => "Rest 2–3 min",
            <= 12 => "Rest 90 sec – 2 min",
            <= 20 => "Rest 1–1.5 min",
            _ => "Rest about 1 min",
        };
    }

    /// <summary>The weight added or taken off by a hint until the user picks a step: dumbbells are per dumbbell.</summary>
    public static double DefaultStepKg(ExerciseEquipment equipment) => equipment == ExerciseEquipment.Dumbbell ? 2 : 2.5;

    private static ExerciseInfo X(ExerciseEquipment equipment, bool compound, int tier, string movement,
        string setup, string avoid, string breathe) =>
        new(equipment, compound, (ExerciseTier)tier, movement, setup, avoid, breathe);

    private const ExerciseEquipment Bar = ExerciseEquipment.Barbell, Db = ExerciseEquipment.Dumbbell,
        Cable = ExerciseEquipment.Cable, Machine = ExerciseEquipment.Machine, Smith = ExerciseEquipment.Smith,
        Body = ExerciseEquipment.Bodyweight;

    public static IReadOnlyDictionary<int, ExerciseInfo> ById { get; } = new Dictionary<int, ExerciseInfo>
    {
        // Chest
        [1] = X(Bar, true, 1, "flat-press", "Feet flat, shoulder blades pinched, eyes under the bar.",
            "Bouncing the bar off your chest.", "In on the way down, out as you press."),
        [2] = X(Bar, true, 1, "incline-press", "Bench at about 30 degrees, bar over your upper chest.",
            "A steep bench that turns it into a shoulder press.", "In as you lower, out as you press."),
        [3] = X(Db, true, 1, "flat-press", "Lie flat, dumbbells beside your chest, wrists straight.",
            "Clanking the weights together at the top.", "In on the way down, out as you press."),
        [4] = X(Db, true, 1, "incline-press", "Bench at about 30 degrees, elbows a little below shoulders.",
            "Flaring your elbows straight out to the sides.", "In as you lower, out as you press."),
        [5] = X(Cable, false, 1, "chest-fly", "Step forward between the cables, elbows slightly bent.",
            "Bending and straightening your arms like a press.", "Out as your hands come together."),
        [6] = X(Body, true, 1, "push-up", "Hands under shoulders, body straight from head to heels.",
            "Letting your hips sag or stick up.", "In on the way down, out as you push."),
        [49] = X(Smith, true, 2, "flat-press", "Set the bench so the bar comes down to mid chest.",
            "Skipping the safety stops.", "In as you lower, out as you press."),
        [50] = X(Smith, true, 2, "incline-press", "Incline bench, bar coming down to your upper chest.",
            "Lowering the bar toward your neck.", "In as you lower, out as you press."),
        [51] = X(Body, true, 2, "dip", "Grip the wide bars and lean your chest forward.",
            "Dropping deeper than your shoulders are happy with.", "In on the way down, out as you push up."),
        [66] = X(Machine, true, 1, "flat-press", "Set the seat so the handles line up with mid chest.",
            "Letting your shoulders roll forward.", "Out as you press, in as you return."),
        [67] = X(Machine, false, 1, "chest-fly", "Back against the pad, handles at chest height.",
            "Letting the arms swing back too far.", "Out as you squeeze, in as you open."),
        [68] = X(Db, false, 2, "chest-fly", "Lie flat, weights above your chest, elbows slightly bent.",
            "Going so low that your shoulders strain.", "In as you open, out as you close."),
        [10004] = X(Bar, true, 2, "flat-press", "Lock your legs in on the decline bench, eyes under the bar.",
            "Lowering the bar toward your neck.", "In as you lower, out as you press."),
        [10005] = X(Cable, false, 2, "chest-fly", "High cables, lean in a little, elbows slightly bent.",
            "Bending your elbows more to move more weight.", "Out as your hands cross, in as they open."),

        // Back
        [7] = X(Body, true, 2, "pull-up", "Hang with hands just wider than shoulders, palms away.",
            "Swinging or kicking to get up.", "Out as you pull, in as you lower."),
        [8] = X(Cable, true, 1, "pulldown", "Thighs under the pad, grip wide, chest up.",
            "Leaning far back and yanking the bar.", "Out as you pull down, in as it rises."),
        [9] = X(Bar, true, 1, "barbell-row", "Hinge at the hips, back flat, bar hanging below your knees.",
            "Rounding your back or jerking the weight up.", "Out as you row, in as you lower."),
        [10] = X(Cable, true, 1, "cable-row", "Sit tall, knees soft, arms stretched out in front.",
            "Rocking your body to move the weight.", "Out as you pull, in as you reach forward."),
        [11] = X(Db, true, 1, "one-arm-row", "One knee and hand on the bench, back flat.",
            "Twisting your torso to lift the weight.", "Out as you row, in as you lower."),
        [12] = X(Bar, true, 2, "deadlift", "Bar over mid foot, hips back, back flat, arms straight.",
            "Rounding your back as the bar leaves the floor.", "Breathe in and brace, out once you stand."),
        [52] = X(Bar, true, 2, "barbell-row", "Chest on the pad, feet on the plate, arms fully stretched.",
            "Lifting your chest off the pad to finish the row.", "Out as you row, in as you lower."),
        [53] = X(Machine, true, 2, "machine-row", "Chest on the pad, handles within a full arm's reach.",
            "Shrugging your shoulders up to your ears.", "Out as you pull, in as you return."),
        [54] = X(Cable, true, 2, "cable-row", "Sit tall with the close handle, knees soft.",
            "Leaning back to finish the pull.", "Out as you pull, in as you reach."),
        [55] = X(Cable, true, 2, "cable-row", "Sit tall with a wide bar, hands wider than shoulders.",
            "Pulling with your hands instead of your elbows.", "Out as you pull, in as you reach."),
        [69] = X(Db, true, 1, "supported-row", "Lie chest down on an incline bench, arms hanging.",
            "Lifting your chest off the pad.", "Out as you row, in as you lower."),
        [70] = X(Body, true, 2, "pull-up", "Hang with palms facing you, hands shoulder width.",
            "Stopping short of straight arms at the bottom.", "Out as you pull, in as you lower."),
        [71] = X(Cable, true, 2, "pulldown", "Thighs under the pad, close handle, chest up.",
            "Pulling the handle down to your stomach.", "Out as you pull, in as it rises."),
        [72] = X(Body, false, 2, "back-extension", "Hips just above the pad edge, ankles locked in.",
            "Swinging up past a straight line.", "In as you lower, out as you lift."),
        [10006] = X(Machine, true, 1, "machine-row", "Set the seat so the handles line up with your lower chest.",
            "Lifting your chest off the pad to pull more.", "Out as you row, in as you return."),
        [10007] = X(Cable, false, 2, "straight-arm-pulldown", "High cable, hinge a little, arms nearly straight.",
            "Bending your elbows and turning it into a pushdown.", "Out as you pull down, in as it rises."),

        // Shoulders
        [13] = X(Bar, true, 1, "overhead-press", "Bar at your collarbones, glutes and stomach tight.",
            "Arching your lower back to push the bar up.", "Brace, press, and breathe out at the top."),
        [14] = X(Db, true, 1, "overhead-press", "Sit tall, dumbbells at shoulder height, elbows under.",
            "Arching away from the back rest.", "Out as you press, in as you lower."),
        [15] = X(Cable, false, 1, "lateral-raise", "Side on, cable level with your lowered hand, handle in the far hand.",
            "Swinging your body to start the lift.", "Out as you raise, in as you lower."),
        [16] = X(Db, false, 2, "rear-delt", "Hinge forward, back flat, weights hanging below chest.",
            "Using weight so heavy that your back heaves.", "Out as you raise, in as you lower."),
        [17] = X(Cable, false, 1, "face-pull", "Rope at face height, step back until arms are straight.",
            "Letting your elbows drop below your hands.", "Out as you pull, in as you reach."),
        [56] = X(Db, false, 1, "lateral-raise", "Stand tall, weights by your sides, elbows soft.",
            "Raising the weights above shoulder height.", "Out as you raise, in as you lower."),
        [73] = X(Machine, true, 1, "overhead-press", "Seat set so the handles start at shoulder height.",
            "Locking your elbows hard at the top.", "Out as you press, in as you lower."),
        [74] = X(Db, true, 2, "overhead-press", "Start palms facing you at chin height, sit tall.",
            "Rushing the turn of your wrists.", "Out as you press, in as you lower."),
        [75] = X(Machine, false, 1, "rear-delt", "Face the pad, handles at shoulder height.",
            "Pulling your shoulder blades hard together.", "Out as you open, in as you return."),
        [10008] = X(Machine, false, 1, "lateral-raise", "Seat set so your shoulders line up with the pivots.",
            "Shrugging to lift the pads.", "Out as you raise, in as you lower."),
        [10009] = X(Db, false, 2, "front-raise", "Stand tall, weights in front of your thighs, elbows soft.",
            "Leaning back to swing the weights up.", "Out as you raise, in as you lower."),
        [10010] = X(Bar, false, 2, "shrug", "Stand tall, hands just outside your hips, arms straight.",
            "Rolling your shoulders in circles.", "Out as you shrug, in as you lower."),
        [10011] = X(Db, false, 2, "shrug", "Stand tall, weights at your sides, palms facing in.",
            "Bending your elbows to help the lift.", "Out as you shrug, in as you lower."),

        // Biceps
        [18] = X(Bar, false, 1, "curl", "Stand tall, hands shoulder width, elbows at your sides.",
            "Swinging your hips to lift the bar.", "Out as you curl, in as you lower."),
        [19] = X(Db, false, 1, "curl", "Stand tall, palms forward, elbows close to your body.",
            "Letting your elbows drift forward.", "Out as you curl, in as you lower."),
        [20] = X(Db, false, 1, "hammer-curl", "Palms facing each other, elbows at your sides.",
            "Swinging the weights up.", "Out as you curl, in as you lower."),
        [21] = X(Bar, false, 1, "preacher-curl", "Upper arms flat on the pad, armpits near its top.",
            "Snapping your elbows straight at the bottom.", "Out as you curl, in as you lower."),
        [57] = X(Db, false, 2, "hammer-curl", "Upper arm on the pad, palm facing inward.",
            "Dropping fast into a locked elbow.", "Out as you curl, in as you lower."),
        [58] = X(Db, false, 2, "incline-curl", "Lie back on an incline bench, arms hanging straight.",
            "Bringing your elbows forward as you curl.", "Out as you curl, in as you lower."),
        [76] = X(Cable, false, 1, "curl", "Low cable, stand close, elbows at your sides.",
            "Leaning back against the weight.", "Out as you curl, in as you lower."),
        [10012] = X(Bar, false, 2, "curl", "Grip the angled parts of the bar, elbows at your sides.",
            "Swinging your hips to lift the bar.", "Out as you curl, in as you lower."),
        [10013] = X(Machine, false, 2, "preacher-curl", "Upper arms flat on the pad, elbows level with the pivot.",
            "Lifting your elbows off the pad.", "Out as you curl, in as you lower."),

        // Triceps
        [22] = X(Cable, false, 1, "pushdown", "High cable, elbows pinned to your sides.",
            "Letting your elbows travel up and down.", "Out as you push down, in as it rises."),
        [23] = X(Bar, false, 2, "lying-extension", "Lie flat, bar above you, upper arms still.",
            "Flaring your elbows wide.", "In as you lower, out as you extend."),
        [24] = X(Db, false, 1, "overhead-extension", "Hold one weight overhead, elbows pointing up.",
            "Arching your lower back.", "In as you lower, out as you extend."),
        [25] = X(Bar, true, 3, "jm-press", "Narrow grip, lower the bar toward your chin, elbows forward.",
            "Going heavy before you have learned the path.", "In as you lower, out as you press."),
        [26] = X(Body, true, 2, "dip", "Parallel bars, body upright, elbows close.",
            "Shrugging as you lower.", "In on the way down, out as you push up."),
        [59] = X(Cable, false, 2, "pushdown", "One hand on the handle, elbow tucked to your side.",
            "Turning your body to push harder.", "Out as you push down, in as it rises."),
        [77] = X(Cable, false, 1, "pushdown", "Rope on a high cable, elbows at your sides.",
            "Leaning your weight over the rope.", "Out as you push and spread, in as it rises."),
        [78] = X(Cable, false, 2, "overhead-extension", "Face away from the cable, rope behind your head.",
            "Letting your elbows swing out wide.", "In as you bend, out as you extend."),
        [10014] = X(Machine, false, 1, "machine-extension", "Upper arms on the pad, elbows level with the pivot.",
            "Lifting your elbows as you push.", "Out as you extend, in as you return."),
        [10015] = X(Machine, true, 2, "dip", "Sit tall, handles by your sides, elbows pointing back.",
            "Shrugging as the handles come up.", "Out as you push down, in as it rises."),

        // Quads
        [27] = X(Bar, true, 1, "squat", "Bar on your upper back, feet shoulder width, brace.",
            "Knees caving inward on the way up.", "In and brace going down, out coming up."),
        [28] = X(Machine, true, 1, "leg-press", "Feet shoulder width on the plate, lower back on the pad.",
            "Locking your knees hard at the top.", "In as you lower, out as you press."),
        [29] = X(Machine, false, 1, "leg-extension", "Knees level with the machine's pivot, pad above ankles.",
            "Kicking the weight up with a jolt.", "Out as you straighten, in as you lower."),
        [30] = X(Db, true, 2, "lunge", "Back foot on a bench, front foot well forward.",
            "Standing so close that your front heel lifts.", "In going down, out coming up."),
        [31] = X(Bar, true, 2, "front-squat", "Bar on the front of your shoulders, elbows high.",
            "Letting your elbows drop.", "Brace going down, out coming up."),
        [60] = X(Machine, true, 2, "machine-squat", "Back flat on the pad, feet slightly forward.",
            "Lifting your hips off the pad.", "In as you lower, out as you push."),
        [79] = X(Db, true, 1, "goblet-squat", "Hold one weight at your chest, feet shoulder width.",
            "Rounding forward as you sit down.", "In going down, out coming up."),
        [10016] = X(Smith, true, 2, "squat", "Bar on your upper back, feet a little forward, safeties set.",
            "Knees caving inward on the way up.", "In and brace going down, out coming up."),
        [10017] = X(Db, true, 2, "lunge", "Whole foot on a knee-high box, stand up through that leg.",
            "Pushing off hard with the back foot.", "Out as you step up, in coming down."),

        // Hamstrings
        [32] = X(Bar, true, 1, "romanian-deadlift", "Soft knees, push your hips back, bar close to your legs.",
            "Rounding your back to reach lower.", "In as you hinge, out as you stand."),
        [33] = X(Machine, false, 1, "leg-curl", "Lie flat, pad just above your heels.",
            "Lifting your hips off the bench.", "Out as you curl, in as you lower."),
        [34] = X(Machine, false, 1, "leg-curl", "Thigh pad snug, knees level with the pivot.",
            "Letting the weight fly back up.", "Out as you curl, in as you return."),
        [35] = X(Bar, true, 3, "good-morning", "Bar on your upper back, soft knees, hinge at the hips.",
            "Using heavy weight before your hinge is solid.", "In and brace down, out coming up."),
        [80] = X(Bar, true, 2, "romanian-deadlift", "Legs nearly straight, back flat, bar close to your shins.",
            "Chasing the floor with a rounded back.", "In as you lower, out as you stand."),
        [81] = X(Db, true, 1, "romanian-deadlift", "Weights in front of your thighs, soft knees, hips back.",
            "Squatting it instead of hinging.", "In as you hinge, out as you stand."),

        // Glutes
        [36] = X(Bar, true, 1, "hip-thrust", "Upper back on a bench, bar over your hips, feet flat.",
            "Arching your back at the top.", "Out as you drive up, in as you lower."),
        [37] = X(Body, false, 1, "hip-thrust", "Lie on your back, knees bent, heels near your hips.",
            "Pushing through your toes.", "Out as you lift, in as you lower."),
        [38] = X(Cable, false, 2, "kickback", "Ankle strap on a low cable, hold the frame.",
            "Arching your back to kick higher.", "Out as you kick back, in as you return."),
        [39] = X(Db, true, 1, "lunge", "Stand tall with weights, take a long step forward.",
            "Short steps that push your knee far forward.", "In as you lower, out as you step up."),
        [82] = X(Machine, false, 1, "abduction", "Sit tall, pads against the outsides of your knees.",
            "Bouncing the pads apart.", "Out as you open, in as you close."),
        [83] = X(Machine, false, 2, "adduction", "Sit tall, pads against the insides of your knees.",
            "Starting wider than feels comfortable.", "Out as you squeeze, in as you open."),
        [10018] = X(Machine, true, 1, "hip-thrust", "Back on the pad, belt or bar over your hips, feet flat.",
            "Arching your back at the top.", "Out as you drive up, in as you lower."),

        // Calves
        [40] = X(Machine, false, 1, "standing-calf", "Balls of your feet on the step, legs straight.",
            "Bouncing without a stretch at the bottom.", "Out as you rise, in as you lower."),
        [41] = X(Machine, false, 1, "seated-calf", "Pad on your lower thighs, balls of your feet on the step.",
            "Rushing through half reps.", "Out as you rise, in as you lower."),
        [42] = X(Machine, false, 2, "press-calf", "Balls of your feet on the plate's edge, safeties on.",
            "Letting your feet slip toward the edge.", "Out as you push, in as you return."),

        // Core
        [43] = X(Body, false, 1, "plank", "Elbows under shoulders, body in one straight line.",
            "Letting your hips drop.", "Keep breathing slowly; don't hold it."),
        [44] = X(Body, false, 2, "leg-raise", "Hang from the bar, shoulders active, legs together.",
            "Swinging to throw your legs up.", "Out as your legs rise, in as they lower."),
        [45] = X(Cable, false, 1, "crunch", "Kneel facing the cable, rope beside your head.",
            "Sitting back with your hips instead of curling.", "Out as you crunch, in as you rise."),
        [46] = X(Body, false, 3, "rollout", "Kneel, wheel under your shoulders, stomach tight.",
            "Rolling so far that your back sags.", "In as you roll out, out as you return."),
        [47] = X(Body, false, 2, "twist", "Sit, lean back a little, chest up, hands together.",
            "Only moving your arms from side to side.", "Out on each twist."),
        [48] = X(Body, false, 2, "crunch", "Lock your feet on the decline bench, hands at your chest.",
            "Pulling on your neck.", "Out as you curl up, in as you lower."),
        [84] = X(Body, false, 1, "leg-raise", "Hang from the bar and bring your knees up.",
            "Swinging between reps.", "Out as your knees rise, in as they lower."),
        [20001] = X(Body, false, 2, "leg-raise", "Forearms on the pads, back flat against the backrest.",
            "Arching your lower back off the pad.", "Out as your legs rise, in as they lower."),
        [10001] = X(Machine, false, 1, "crunch", "Set the seat so the pivot is level with your lower ribs.",
            "Pulling with your arms instead of your stomach.", "Out as you crunch, in as you rise."),
        [10002] = X(Body, false, 2, "crunch", "Lie on your back, knees bent, hands by your head.",
            "Pulling on your neck.", "Out as you curl up, in as you lower."),
        [10003] = X(Body, false, 2, "plank", "On one forearm, elbow under shoulder, hips lifted.",
            "Letting your hips sag or roll back.", "Keep breathing slowly; don't hold it."),

        // Forearms
        [61] = X(Cable, false, 1, "wrist-curl", "Forearms resting, palms up, low cable.",
            "Lifting your forearms off the support.", "Out as you curl, in as you lower."),
        [62] = X(Cable, false, 2, "wrist-extension", "Forearms resting, palms down, low cable.",
            "Using more weight than your wrists can control.", "Out as you lift, in as you lower."),
        [63] = X(Bar, false, 2, "reverse-curl", "Palms down grip, elbows at your sides.",
            "Letting your wrists bend back.", "Out as you curl, in as you lower."),
        [64] = X(Bar, false, 1, "wrist-curl", "Forearms on a bench or thighs, palms up.",
            "Jerking the bar with your arms.", "Breathe steadily through each rep."),
        [65] = X(Bar, false, 1, "wrist-extension", "Forearms on a bench or thighs, palms down.",
            "Going heavy; these muscles are small.", "Breathe steadily through each rep."),
    };
}
