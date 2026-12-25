# Heliosphere

The loopback web app presents one open design choice at a time. Publish only decisions that benefit from human judgment. Lighting studies, sound playback and the Flora gallery are optional. They never add to the decision count. A choice takes one tap. Text is optional.

## Local session

Use Python 3.11 or newer and keep the state directory outside the served gallery. The launcher can also use an existing gallery with exported media. Copying the web client leaves the catalog and artwork intact.

```sh
mkdir -p "$HOME/Heliosphere/gallery/media" "$HOME/Heliosphere/state"
cp Tools/Review/*.{css,js,html} LICENSE Assets/StreamingAssets/Source.txt "$HOME/Heliosphere/gallery/"
python3 -B Tools/Review/serve.py --root "$HOME/Heliosphere/gallery" --notes "$HOME/Heliosphere/state/feedback.json"
```

Open [the local inbox](http://127.0.0.1:18765/). The service persists answers in `inbox.json` beside the notes file and sends changes over `/events`. UI files refresh after pending edits and audio playback finish. The server runs while its process is active. Restarts retain the inbox and replies.

An existing `catalog.js` supplies the gallery as `window.REVIEW`. The lighting report uses `lighting.html`, `frame-times.csv` and matching camera images in `media/`. To enable the sound comparison, copy the two [Unity captures](../Tests/Storm/README.md) to `media/storm-before.wav` and `media/storm-after.wav`. The listener controls use the fixed hatch walk in that test.

## Operating the inbox

Run from the project root. Both commands default to port 18765. Supply `--port` before the subcommand to use a separate test instance.

```sh
python3 -B Tools/Review/heliosphere.py list
python3 -B Tools/Review/heliosphere.py feedback
python3 -B Tools/Review/heliosphere.py watch
python3 -B Tools/Review/heliosphere.py publish question.json
python3 -B Tools/Review/heliosphere.py inspect stern
```

A question has a stable ID, a team, a short question and one or more options. Put images beside the JSON file or reference an existing `media/` asset. Include a recommendation only when there is a concrete reason.

```json
{
  "id": "stern",
  "team": "Ship design",
  "question": "Which engineering layout?",
  "options": [
    {"id": "perimeter", "label": "Compact bay", "image": "compact.png"},
    {"id": "island", "label": "Walk-around", "image": "extended.png"}
  ],
  "recommended": "perimeter",
  "reason": "This fits the existing stern."
}
```

Use `close stern --revision N` with the current revision to withdraw an item while retaining its answer. Republishing with `--revision N` replaces it and clears the prior answer. A stale revision is rejected so an old browser tab cannot overwrite a newer decision.

Run `python3 -B -m unittest discover -s Tools/Review` to exercise persistence, live notifications, concurrent votes, uploads, media seeking and error handling in temporary directories.

## Flora families

Use the paired [Unity capture commands](../Tests/Flora/README.md) to record the portraits and canopy footage. Run the following against the exported gallery. It checks the lineages, replaces media atomically and updates the catalog last. Existing feedback stays keyed to the same species, variety and population.

```sh
python3 -B Tools/Review/lineages.py /tmp/heliopause-flora "$HOME/Heliosphere/gallery" --trees /tmp/heliopause-canopies
```

Open [Tidewillow](http://127.0.0.1:18765/gallery.html#tidewillow), choose a named variety and use **Compare siblings** to see both populations side by side. [Ribbon Sedge](http://127.0.0.1:18765/gallery.html#grass) shows the old wind response on the left and the new one on the right. Use **Feedback** to mark a detail or tap a suggestion.
