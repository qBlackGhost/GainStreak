import ActivityKit
import Foundation
import WidgetKit

// The app's side of the Live Activity (0.20.0). ActivityKit has no Objective-C API, so the C# head can't call it
// directly: these two C functions are what IosLiveActivity calls, through function pointers. They return at once; the
// work runs in order on a task chain, so a quick show-show-end can't arrive out of order.

private let lock = NSLock()
private var chain: Task<Void, Never>?

/// Runs `work` after everything queued before it.
private func enqueue(_ work: @escaping @Sendable () async -> Void) {
    lock.lock()
    let previous = chain
    chain = Task {
        await previous?.value
        await work()
    }
    lock.unlock()
}

/// Starts the activity, or updates the one for this workout. A leftover activity from another workout ends. Starting
/// only works while the app is in front; from the background only the update goes through, which is all it needs: the
/// app keeps the activity up from the moment the workout starts.
@_cdecl("gs_live_activity_show")
public func gs_live_activity_show(_ dayName: UnsafePointer<CChar>, _ percent: Int32, _ doneSets: Int32,
                                  _ plannedSets: Int32, _ nextExercise: UnsafePointer<CChar>?,
                                  _ startedAt: Double, _ endsAt: Double, _ timeLeft: UnsafePointer<CChar>?) {
    let day = String(cString: dayName)
    let left = timeLeft.map { String(cString: $0) }
    let next = nextExercise.map { String(cString: $0) }
    guard #available(iOS 16.2, *) else { return }
    let attributes = WorkoutActivityAttributes(dayName: day, startedAt: Date(timeIntervalSince1970: startedAt),
                                               endsAt: Date(timeIntervalSince1970: endsAt))
    var newState = WorkoutActivityAttributes.ContentState(percent: Int(percent), doneSets: Int(doneSets),
                                                          plannedSets: Int(plannedSets), nextExercise: next)
    newState.timeLeft = left
    let state = newState
    enqueue {
        let content = ActivityContent(state: state, staleDate: attributes.endsAt)
        var mine: Activity<WorkoutActivityAttributes>?
        for activity in Activity<WorkoutActivityAttributes>.activities {
            // 0.27.1: any activity still on screen counts as this workout's, not only an .active one. A just-requested
            // activity isn't .active yet, so the first sets (logged seconds after Start) used to end it and request a
            // new one, which fails once the phone is locked: the Lock Screen kept the start's numbers.
            let live = activity.activityState != .ended && activity.activityState != .dismissed
            let same = abs(activity.attributes.startedAt.timeIntervalSince(attributes.startedAt)) < 1
            if mine == nil, live, same {
                mine = activity
            } else {
                await activity.end(nil, dismissalPolicy: .immediate)
            }
        }
        if let mine {
            if mine.content.state != state { await mine.update(content) }
        } else if ActivityAuthorizationInfo().areActivitiesEnabled {
            _ = try? Activity.request(attributes: attributes, content: content, pushType: nil)
        }
    }
}

/// The cardio session's activity (0.28.0, C2): the same activity type, drawn as a runner in a ring. `runningSince` is 0
/// while the timer is paused or the phone is away from the gym. Any cardio activity already showing is updated, whatever
/// its start; a workout's activity ends.
@_cdecl("gs_live_activity_show_cardio")
public func gs_live_activity_show_cardio(_ seconds: Int32, _ runningSince: Double, _ points: Int32, _ leftGym: Int32,
                                         _ startedAt: Double, _ endsAt: Double) {
    guard #available(iOS 16.2, *) else { return }
    let attributes = WorkoutActivityAttributes(dayName: "Cardio", startedAt: Date(timeIntervalSince1970: startedAt),
                                               endsAt: Date(timeIntervalSince1970: endsAt))
    let state = WorkoutActivityAttributes.ContentState(
        percent: 0, doneSets: 0, plannedSets: 0, nextExercise: nil, kind: "cardio", cardioSeconds: Int(seconds),
        runningSince: runningSince > 0 ? Date(timeIntervalSince1970: runningSince) : nil, cardioPoints: Int(points),
        leftGym: leftGym != 0)
    enqueue {
        let content = ActivityContent(state: state, staleDate: attributes.endsAt)
        var mine: Activity<WorkoutActivityAttributes>?
        for activity in Activity<WorkoutActivityAttributes>.activities {
            let live = activity.activityState != .ended && activity.activityState != .dismissed
            if mine == nil, live, activity.content.state.isCardio {
                mine = activity
            } else {
                await activity.end(nil, dismissalPolicy: .immediate)
            }
        }
        if let mine {
            if mine.content.state != state { await mine.update(content) }
        } else if ActivityAuthorizationInfo().areActivitiesEnabled {
            _ = try? Activity.request(attributes: attributes, content: content, pushType: nil)
        }
    }
}

/// The Home Screen widgets (Phase 24): the app has just saved a new widget.json in the App Group, so they redraw.
@_cdecl("gs_widgets_reload")
public func gs_widgets_reload() {
    WidgetCenter.shared.reloadAllTimelines()
}

/// Ends every workout activity: the workout finished, ended or stopped by itself, or the user signed out.
@_cdecl("gs_live_activity_end")
public func gs_live_activity_end() {
    guard #available(iOS 16.2, *) else { return }
    enqueue {
        for activity in Activity<WorkoutActivityAttributes>.activities {
            await activity.end(nil, dismissalPolicy: .immediate)
        }
    }
}
