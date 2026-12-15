import ActivityKit
import SwiftUI
import WidgetKit

// The widget extension (0.20.0): draws the live workout's Live Activity in the Dynamic Island and on the Lock Screen.
// The data comes from the app (WorkoutActivityAttributes); nothing here reads the database. Since Phase 24 it also
// holds the Home Screen widgets (iOS 17) and the Control Center controls (iOS 18), in HomeWidgets.swift.

@main
struct GainStreakWidgets: WidgetBundle {
    var body: some Widget {
        WorkoutLiveActivity()
        if #available(iOS 17.0, *) {
            StatWidget()
            PlanWidget()
            ProgressWidget()
            BodyWidget()
            OverviewWidget()
        }
        if #available(iOS 18.0, *) { StartWorkoutControl() }
        if #available(iOS 18.0, *) { TodayPlanControl() }
        if #available(iOS 18.0, *) { LogWeightControl() }
    }
}

/// The app's accent and its dark page (GainStreakResources' Accent and PageBg).
private let accent = Color(red: 0xC6 / 255, green: 0xF4 / 255, blue: 0x32 / 255)
private let track = Color.white.opacity(0.18)
/// The ring's own track (0.28.0): stronger than the progress bars', so the unfilled part reads on the black island.
private let ringTrack = Color.white.opacity(0.34)
private let page = Color.black

/// A tap on the Live Activity opens the live workout on Home (0.28.0): the same gainstreak://open/<target> links as the
/// widgets (WidgetLink.cs).
private let liveLink = URL(string: "gainstreak://open/live")!

struct WorkoutLiveActivity: Widget {
    var body: some WidgetConfiguration {
        ActivityConfiguration(for: WorkoutActivityAttributes.self) { context in
            Group {
                if context.state.isCardio {
                    CardioLockScreenView(attributes: context.attributes, state: context.state)
                } else {
                    LockScreenView(attributes: context.attributes, state: context.state)
                }
            }
                .activityBackgroundTint(page)
                .activitySystemActionForegroundColor(accent)
                .widgetURL(liveLink)
        } dynamicIsland: { context in
            let state = context.state
            return DynamicIsland {
                DynamicIslandExpandedRegion(.leading) {
                    if state.isCardio {
                        CardioRing(state: state, lineWidth: 6) { Runner(size: 20) }
                            .frame(width: 48, height: 48)
                            .padding(.leading, 4)
                    } else {
                        Ring(percent: state.percent, lineWidth: 6) { Dumbbell(size: 18) }
                        .frame(width: 48, height: 48)
                        .padding(.leading, 4)
                    }
                }
                DynamicIslandExpandedRegion(.trailing) {
                    if state.isCardio {
                        CardioTimer(attributes: context.attributes, state: state)
                            .font(.system(size: 15, weight: .semibold))
                            .foregroundStyle(.secondary)
                            .frame(maxHeight: .infinity)
                            .padding(.trailing, 4)
                    } else {
                        WorkoutTimer(attributes: context.attributes)
                            .font(.system(size: 15, weight: .semibold))
                            .foregroundStyle(.secondary)
                            .frame(maxHeight: .infinity)
                            .padding(.trailing, 4)
                    }
                }
                DynamicIslandExpandedRegion(.center) {
                    if state.isCardio {
                        Text("Cardio")
                            .font(.system(size: 15, weight: .semibold))
                            .lineLimit(1)
                    } else {
                        // The exercise sits right under the day (0.29.0): in the bottom row the ring pushed it away
                        VStack(spacing: 3) {
                            DayTitle(dayName: context.attributes.dayName)
                                .font(.system(size: 15, weight: .semibold))
                                .lineLimit(1)
                            Text(state.nextExercise ?? "All sets done")
                                .font(.system(size: 14, weight: .medium))
                                .multilineTextAlignment(.center)
                                .lineLimit(2)
                        }
                    }
                }
                DynamicIslandExpandedRegion(.bottom) {
                    if state.isCardio {
                        CardioDetails(state: state).padding(.horizontal, 4)
                    } else {
                        IslandProgress(state: state).padding(.horizontal, 4)
                    }
                }
            } compactLeading: {
                if state.isCardio {
                    CardioRing(state: state, lineWidth: 3) { Runner(size: 10) }
                        .frame(width: 22, height: 22)
                } else {
                    Ring(percent: state.percent, lineWidth: 3) { Dumbbell(size: 9) }
                        .frame(width: 22, height: 22)
                }
            } compactTrailing: {
                if state.isCardio {
                    // While it runs the points are not redrawn in the background: only the ring moves (backlog 13)
                    if state.runningSince == nil {
                        Text("+\(state.cardioPoints ?? 0)")
                            .font(.system(size: 14, weight: .bold))
                            .monospacedDigit()
                            .foregroundStyle(sky)
                    }
                } else {
                    Text("\(state.percent)%")
                        .font(.system(size: 14, weight: .bold))
                        .monospacedDigit()
                        .foregroundStyle(accent)
                }
            } minimal: {
                // Sharing the island with another app (music, a timer): the same ring and dumbbell, on one side
                if state.isCardio {
                    CardioRing(state: state, lineWidth: 3) { Runner(size: 11) }
                        .frame(width: 24, height: 24)
                } else {
                    Ring(percent: state.percent, lineWidth: 3) { Dumbbell(size: 10) }
                    .frame(width: 24, height: 24)
                }
            }
            .keylineTint(state.isCardio ? sky : accent)
            .widgetURL(liveLink)
        }
    }
}

/// The streak flame's orange (the drafts' flame, 0.27.1).
private let flameOrange = Color(red: 0xFF / 255, green: 0x7A / 255, blue: 0x1A / 255)

/// "Push" with the app's outline flame in orange before it (0.27.1), not the emoji.
struct DayTitle: View {
    let dayName: String

    var body: some View {
        HStack(spacing: 5) {
            Image(systemName: "flame").foregroundStyle(flameOrange)
            Text(dayName)
        }
    }
}

/// The dumbbell inside the island's ring (0.27.1).
struct Dumbbell: View {
    let size: CGFloat

    var body: some View {
        Image(systemName: "dumbbell.fill")
            .font(.system(size: size, weight: .bold))
            .foregroundStyle(accent)
    }
}

/// The expanded island's bottom row (0.27.1): the sets done and the percent in lime.
struct IslandProgress: View {
    let state: WorkoutActivityAttributes.ContentState

    var body: some View {
        // No bar (backlog 13): the ring already shows the progress
        HStack(spacing: 8) {
            Text("\(state.doneSets) of \(state.plannedSets) sets")
                .font(.system(size: 14))
                .monospacedDigit()
                .foregroundStyle(.secondary)
            Spacer()
            Text("\(state.percent)%")
                .font(.system(size: 14, weight: .bold))
                .monospacedDigit()
                .foregroundStyle(accent)
                .fixedSize()
        }
    }
}

/// The percent as an arc, like the live card's.
struct Ring<Label: View>: View {
    let percent: Int
    let lineWidth: CGFloat
    @ViewBuilder let label: () -> Label

    var body: some View {
        ZStack {
            // Inset by half the stroke, so the whole stroke stays inside the frame (0.28.0): centred on the edge, half of
            // it was clipped by the island
            Circle().inset(by: lineWidth / 2).stroke(ringTrack, lineWidth: lineWidth)
            Circle().inset(by: lineWidth / 2)
                .trim(from: 0, to: CGFloat(min(max(percent, 0), 100)) / 100)
                .stroke(accent, style: StrokeStyle(lineWidth: lineWidth, lineCap: .round))
                .rotationEffect(.degrees(-90))
            label()
        }
    }
}

/// Counts up from the start; stops where the session would stop by itself.
struct WorkoutTimer: View {
    let attributes: WorkoutActivityAttributes

    var body: some View {
        Text(timerInterval: attributes.startedAt...max(attributes.startedAt, attributes.endsAt), countsDown: false)
            .monospacedDigit()
            .multilineTextAlignment(.trailing)
    }
}

/// The day with "Now: Bench press" right under it, the timer and time left beside them, and a bar with the sets.
struct LockScreenView: View {
    let attributes: WorkoutActivityAttributes
    let state: WorkoutActivityAttributes.ContentState

    var body: some View {
        HStack(spacing: 14) {
            Ring(percent: state.percent, lineWidth: 7) {
                // 100% has to fit inside the inset ring (48 pt across) with room to spare: one line, scales down if needed
                Text("\(state.percent)%")
                    .font(.system(size: 12, weight: .bold)).monospacedDigit()
                    .lineLimit(1).minimumScaleFactor(0.6)
                    .padding(.horizontal, 6)
            }
            .frame(width: 62, height: 62)
            VStack(alignment: .leading, spacing: 8) {
                // Two columns (0.29.0): a two-line timer column must not push the exercise away from the day
                HStack(alignment: .top, spacing: 8) {
                    VStack(alignment: .leading, spacing: 4) {
                        DayTitle(dayName: attributes.dayName).font(.system(size: 16, weight: .semibold)).lineLimit(1)
                        Text(state.nextExercise.map { "Now: \($0)" } ?? "All sets done")
                            .font(.system(size: 14, weight: .medium))
                            .lineLimit(2)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    Spacer(minLength: 0)
                    // The time left sits under the running timer (0.28.0)
                    VStack(alignment: .trailing, spacing: 4) {
                        WorkoutTimer(attributes: attributes)
                            .font(.system(size: 14, weight: .medium))
                            .foregroundStyle(.secondary)
                            .frame(width: 70, alignment: .trailing)
                        if let left = state.timeLeft {
                            Text(left)
                                .font(.system(size: 12, weight: .bold))
                                .foregroundStyle(accent)
                                .lineLimit(1)
                        }
                    }
                    .layoutPriority(1)
                }
                HStack(spacing: 8) {
                    Text("\(state.doneSets) of \(state.plannedSets) sets")
                        .font(.system(size: 13))
                        .monospacedDigit()
                        .foregroundStyle(.secondary)
                        .fixedSize()
                }
            }
        }
        .foregroundStyle(.white)
        .padding(16)
    }
}

// ===== Cardio (0.28.0, C2): a runner in a ring that fills over the three steps, 10, 20 and 30 minutes =====

/// Cardio's accent (GainStreakResources' Sky).
private let sky = Color(red: 0x4C / 255, green: 0xC9 / 255, blue: 0xF0 / 255)

struct Runner: View {
    let size: CGFloat

    var body: some View {
        // The cardio drafts' runner: SF Symbol figure.run, in cardio's sky
        Image(systemName: "figure.run")
            .font(.system(size: size, weight: .bold))
            .foregroundStyle(sky)
    }
}

/// One plain circle that fills over the 30 minutes (no stops at 10 and 20; backlog 13). While running the system fills it by the
/// clock, also while the app sleeps; paused or away it is the frozen fill. The system ring's stroke is thin, so both are.
struct CardioRing<Label: View>: View {
    let state: WorkoutActivityAttributes.ContentState
    let lineWidth: CGFloat
    @ViewBuilder let label: () -> Label

    var body: some View {
        let seconds = Double(state.cardioSeconds ?? 0)
        let w = min(lineWidth, 4.5)
        ZStack {
            if state.runningSince == nil {
                Circle().inset(by: w / 2)
                    .stroke(ringTrack, style: StrokeStyle(lineWidth: w))
            }
            if let since = state.runningSince {
                let origin = since.addingTimeInterval(-seconds)
                ProgressView(timerInterval: origin...origin.addingTimeInterval(1800), countsDown: false) { EmptyView() } currentValueLabel: { EmptyView() }
                    .progressViewStyle(.circular)
                    .tint(sky)
            } else if seconds > 0 {
                Circle().inset(by: w / 2)
                    .trim(from: 0, to: min(seconds / 1800, 1))
                    .stroke(sky, style: StrokeStyle(lineWidth: w, lineCap: .round))
                    .rotationEffect(.degrees(-90))
            }
            label()
        }
    }
}

/// Counts up while running; the frozen time while paused or away from the gym.
struct CardioTimer: View {
    let attributes: WorkoutActivityAttributes
    let state: WorkoutActivityAttributes.ContentState

    var body: some View {
        if let since = state.runningSince {
            let origin = since.addingTimeInterval(-Double(state.cardioSeconds ?? 0))
            Text(timerInterval: origin...max(origin, attributes.endsAt), countsDown: false)
                .monospacedDigit()
                .multilineTextAlignment(.trailing)
        } else {
            let total = state.cardioSeconds ?? 0
            Text(total >= 3600
                 ? String(format: "%d:%02d:%02d", total / 3600, total / 60 % 60, total % 60)
                 : String(format: "%d:%02d", total / 60, total % 60))
                .monospacedDigit()
        }
    }
}

/// "+1 pt · +2 at 20 min", or why it is paused. While it runs, only what stays true by itself: the clock time of the next
/// point (the points are not redrawn in the background; 0.29.0, backlog 13).
struct CardioDetails: View {
    let state: WorkoutActivityAttributes.ContentState

    var body: some View {
        let seconds = state.cardioSeconds ?? 0
        let points = state.cardioPoints ?? 0
        let minutes = seconds / 60
        HStack {
            if state.runningSince != nil, seconds < 1800 {
                HStack(spacing: 4) {
                    Text("Next point at \((seconds / 600 + 1) * 10) min")
                }
                .font(.system(size: 14, weight: .medium))
                .foregroundStyle(Color.white)
                .lineLimit(1)
                Spacer()
            } else {
                Text(state.leftGym == true ? "Left the gym" : (state.runningSince == nil ? "Paused" : "The most cardio earns"))
                    .font(.system(size: 14, weight: .medium))
                    .foregroundStyle(state.leftGym == true ? flameOrange : Color.white)
                    .lineLimit(1)
                Spacer()
                if state.runningSince == nil && points < 3 {
                    Text("+\(points + 1) at \((minutes / 10 + 1) * 10) min")
                        .font(.system(size: 13))
                        .monospacedDigit()
                        .foregroundStyle(.secondary)
                }
            }
        }
    }
}

struct CardioLockScreenView: View {
    let attributes: WorkoutActivityAttributes
    let state: WorkoutActivityAttributes.ContentState

    var body: some View {
        HStack(spacing: 14) {
            CardioRing(state: state, lineWidth: 7) { Runner(size: 24) }
                .frame(width: 62, height: 62)
            VStack(alignment: .leading, spacing: 6) {
                HStack {
                    Text("Cardio").font(.system(size: 16, weight: .semibold)).foregroundStyle(sky).lineLimit(1)
                    Spacer()
                    CardioTimer(attributes: attributes, state: state)
                        .font(.system(size: 14, weight: .medium))
                        .foregroundStyle(.secondary)
                        .frame(width: 70, alignment: .trailing)
                }
                CardioDetails(state: state)
            }
        }
        .foregroundStyle(.white)
        .padding(16)
    }
}
