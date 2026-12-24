# Exercise animations in the app

`pack.py` turns the GIFs (drawn by `tools/gym-gifs/`) into the pose sheets the app ships:

```bash
python3 tools/exercise-anims/pack.py tools/gym-gifs/out
```

Then list the exercise in `src/GymApp.Core/ExerciseAnimations.cs` (which half of the loop is fast: the `fast` flag in
`tools/gym-gifs/exercises.py`).
