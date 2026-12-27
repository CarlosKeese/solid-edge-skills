# Capturing the view without touching it

Measured on SE 2026 (226.00.11.04), 2026-12-27, out of process, on throwaway documents. SE 2023 facts are marked.

## Contents
- What touches the document
- Framing a part or assembly without `Fit`
- Draft sheets
- Size and format
- Closing after an in-context edit

## What touches the document

| Call | `Dirty` | View |
|---|---|---|
| `View.SaveAsImage`, `SheetWindow.SaveAsImage` | stays | untouched |
| `View.GetCamera` → `SetCamera` → put back | stays | identical |
| `SheetWindow.ZoomAreaEx`, `Zoom`, `SetOrigin` | stays | back within 0.36 mm of sheet (about 1 px), not identical |
| `View.Fit` | **True** (also on SE 2023) | lost |

- The call works with SE **minimized**, on a document **in the background** (use its own `doc.Windows.Item(1)`; no `Activate`), and with a user command
  running. A part being edited in context comes out as on the screen: solid, with translucent neighbours.
- Whatever is selected shows in the image, with its dimensions.

## Framing a part or assembly without `Fit`

- In a parallel view the last argument of the camera is the scale in **pixels per metre** (at 1000, a 110.5 mm model spans 111 px). In a
  **perspective** view the same argument is an angle: frame in parallel, then restore the user's camera whole.
- `Window.UsableWidth`/`UsableHeight` come in **points**, not pixels: divide by 0.75 (measured at 100 % Windows scaling only).
- The image shows the window centred, limited by the side that is tighter. Same aspect as the window: nothing is added or cut.

```csharp
static void CaptureTop(dynamic doc, string file)                    // .jpg
{
    dynamic win = doc.Windows.Item(1), view = win.View;
    double ex, ey, ez, tx, ty, tz, ux, uy, uz, scale; bool persp;
    view.GetCamera(out ex, out ey, out ez, out tx, out ty, out tz, out ux, out uy, out uz, out persp, out scale);
    double x0, y0, z0, x1, y1, z1; view.GetModelRange(out x0, out y0, out z0, out x1, out y1, out z1);
    double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2, cz = (z0 + z1) / 2;
    double away = 2 * Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0) + (z1 - z0) * (z1 - z0));
    double w = win.UsableWidth / 0.75, h = win.UsableHeight / 0.75;  // points -> pixels
    try
    {
        double fit = 0.92 * Math.Min(w / (x1 - x0), h / (y1 - y0));  // pixels per metre, 8 % margin
        view.SetCamera(cx, cy, cz + away, cx, cy, cz, 0.0, 1.0, 0.0, false, fit);
        view.SaveAsImage(file, 1600, (int)(1600 * h / w));
    }
    finally { view.SetCamera(ex, ey, ez, tx, ty, tz, ux, uy, uz, persp, scale); }
    if (!System.IO.File.Exists(file)) throw new System.IO.IOException("Solid Edge accepted the call and wrote nothing");
}
```

- For an oblique direction the extent is not the range box side: set the scale to 1000, project the 8 corners with `View.TransformModelToDC` (returns
  integers, in pixels) and derive the scale from their spread.

## Draft sheets

- A draft window has no `View`: `SheetWindow.SaveAsImage` (one parameter fewer: no `AltViewStyle`).
- `ZoomAreaEx(x1, y1, x2, y2)`, in sheet metres, frames the sheet or a piece of it. Read `Zoom` and `GetOrigin` before, put both back after.
- The framed area filled only about 60 % of the image: crop. `GetOrigin` is the **top left** corner of the window in sheet coordinates, and
  `Zoom` 100 is 96 px per inch.
- To read a title block, frame the piece rather than enlarge the image: an A2 title block is unreadable in the whole sheet at 1024 px and sharp
  when framed alone.

## Size and format

- JPG, PNG, BMP and TIF are written on SE 2026. **On SE 2023 `.png` writes nothing, silently** (`errors.md`): use `.jpg`.
- 2560 × 1600 took 0.1 to 0.2 s and about 70 KB; a mold of 171 parts, 0.3 to 0.45 s.

## Closing after an in-context edit

`Close(false)` on an assembly in which a part was edited in place opens the modal question "Save Configuration" ("Salvar Configuração") and the COM call **waits until
somebody answers**. It happens with or without a capture; open, capture and close does not ask.
