import ActivityKit
import Foundation

/// The live workout's Live Activity (0.20.0). Compiled into both the bridge (which starts and updates it) and the
/// widget extension (which draws it), so the two always agree on its shape. ActivityKit matches them by type name.
@available(iOS 16.1, *)
struct WorkoutActivityAttributes: ActivityAttributes {
    struct ContentState: Codable, Hashable {
        /// Working sets done out of the planned ones, 0 to 100.
        var percent: Int
        var doneSets: Int
        var plannedSets: Int
        /// The exercise to do next; nil once every exercise is done.
        var nextExercise: String?
        /// "≈ 20 min left" (0.28.0); nil once every set is done.
        var timeLeft: String?

        // Cardio (0.28.0): the same activity draws a cardio session when `kind` is "cardio". The optional fields keep an
        // activity from before 0.28.0 decodable and leave the workout layout as it was.
        var kind: String?
        /// The seconds counted when this state was sent.
        var cardioSeconds: Int?
        /// When the timer last started running; nil while it is paused or the phone is away from the gym.
        var runningSince: Date?
        var cardioPoints: Int?
        var leftGym: Bool?

        var isCardio: Bool { kind == "cardio" }
    }

    /// "Push", or "Extra workout" on a rest day.
    var dayName: String
    var startedAt: Date
    /// When the session stops by itself (4 hours, or midnight); the timer stops there.
    var endsAt: Date
}
