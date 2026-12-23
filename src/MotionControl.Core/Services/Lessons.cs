using MotionControl.Core.Contracts;

namespace MotionControl.Core.Services;

public sealed record Lesson(string Id, HandPose Pose, string PracticeProfile, Func<string> Name, Func<string> Does, Func<string> How);

/// <summary>The nine moves people learn by matching a shadow on the wall, and how each one is judged.</summary>
public static class Lessons
{
    public const string TogetherProfile = "coach-all";
    public const string VictoryProfile = "coach-v";

    public static IReadOnlyList<Lesson> All { get; } =
    [
        new("open", HandPose.Open, TogetherProfile,
            () => Say.It("Xòe tay", "Open palm"), () => Say.It("sẵn sàng", "get ready"),
            () => Say.It("Xòe cả năm ngón và giữ yên một chút. Động tác nào cũng bắt đầu từ đây.", "Spread all five fingers and hold still for a moment. Every move starts here.")),
        new("point", HandPose.Point, TogetherProfile,
            () => Say.It("Trỏ", "Point"), () => Say.It("di chuột", "move the pointer"),
            () => Say.It("Chìa ngón trỏ ra, mấy ngón kia nắm lại. Con trỏ chạy theo đầu ngón tay.", "Stick out your index finger and fold the rest. The pointer follows your fingertip.")),
        new("pinch", HandPose.Pinch, TogetherProfile,
            () => Say.It("Chụm", "Pinch"), () => Say.It("bấm chuột", "click"),
            () => Say.It("Đang trỏ, giữ yên một nhịp rồi chạm ngón cái vào ngón trỏ.", "While pointing, hold still for a beat, then touch your thumb to your index finger.")),
        new("scroll", HandPose.TwoFingers, TogetherProfile,
            () => Say.It("Hai ngón", "Two fingers"), () => Say.It("cuộn trang", "scroll"),
            () => Say.It("Giơ ngón trỏ và ngón giữa sát nhau rồi đưa cả tay lên hoặc xuống.", "Raise your index and middle fingers together, then move your hand up or down.")),
        new("swipe", HandPose.Open, TogetherProfile,
            () => Say.It("Vẫy ngang", "Wave across"), () => Say.It("trang kế, bài kế", "next page, next song"),
            () => Say.It("Xòe tay, giữ một nhịp rồi vẫy nhanh sang phải hoặc sang trái.", "Open your palm, hold for a beat, then wave quickly to the right or left.")),
        new("victory", HandPose.Victory, VictoryProfile,
            () => Say.It("Chữ V", "V sign"), () => Say.It("phát hoặc dừng", "play or pause"),
            () => Say.It("Tách ngón trỏ và ngón giữa thành chữ V, giữ yên.", "Make a V with your index and middle fingers and hold it.")),
        new("thumbUp", HandPose.ThumbUp, TogetherProfile,
            () => Say.It("Ngón cái lên", "Thumb up"), () => Say.It("to tiếng hơn", "louder"),
            () => Say.It("Nắm tay, dựng ngón cái lên, giữ yên.", "Make a fist, put your thumb up and hold it.")),
        new("thumbDown", HandPose.ThumbDown, TogetherProfile,
            () => Say.It("Ngón cái xuống", "Thumb down"), () => Say.It("nhỏ tiếng hơn", "quieter"),
            () => Say.It("Nắm tay, chúc ngón cái xuống, giữ yên.", "Make a fist, put your thumb down and hold it.")),
        new("fist", HandPose.Fist, TogetherProfile,
            () => Say.It("Nắm tay", "Fist"), () => Say.It("nghỉ tay", "take a break"),
            () => Say.It("Nắm tay lại khi muốn nghỉ hoặc nói chuyện. Xòe ra là dùng tiếp.", "Close your hand when you want a break or a chat. Open it to carry on."))
    ];

    public static Lesson? Find(string id) => All.FirstOrDefault(l => l.Id == id);

    /// <summary>True when the engine has just recognised the move this lesson teaches.</summary>
    public static bool IsDone(string lessonId, GestureFsmDecision decision) => lessonId switch
    {
        "open" => decision is { ActiveCandidate: GestureId.Neutral, IsArmed: true, CoachState: CoachFeedbackState.Armed },
        "point" => decision.FiredGesture == GestureId.Point,
        "pinch" => decision is { FiredGesture: GestureId.Pinch, Action: not ActionType.MoveCursor },
        "scroll" => decision.FiredGesture == GestureId.TwoFingerScroll,
        "swipe" => decision.FiredGesture is GestureId.SwipeLeft or GestureId.SwipeRight,
        "victory" => decision.FiredGesture == GestureId.VictoryHold,
        "thumbUp" => decision.FiredGesture == GestureId.ThumbUp,
        "thumbDown" => decision.FiredGesture == GestureId.ThumbDown,
        "fist" => decision is { ActiveCandidate: GestureId.Fist, HoldProgress: >= 1 },
        _ => false
    };
}
