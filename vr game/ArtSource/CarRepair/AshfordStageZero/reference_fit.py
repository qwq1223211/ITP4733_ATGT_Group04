"""Calibrate reference cameras and compare Stage 0 Unity silhouettes.

Run with Python, numpy, scipy, Pillow and opencv-python-headless.
Distances use Unity metres. Image marks use pixel coordinates local to each
627 x 627 crop (origin upper left). Run "python reference_fit.py --help".
"""

import argparse
import hashlib
import json
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.optimize import least_squares

PROJECT = Path(__file__).resolve().parents[3]
REFERENCE = PROJECT / "ArtSource/CarRepair/Sedan/Replacement/ServiceSedan-Burgundy-Reference.png"
OUT = PROJECT / "Screenshots/Workshop/AshfordStageZero"
SIZE = 627
CROPS = {
    "ref-front-three-quarter": (0, 0),
    "ref-side": (627, 0),
    "ref-rear-three-quarter": (0, 627),
    "ref-front": (627, 627),
}

# The outboard hub face and contact patch centre are distinct landmarks.
# In oblique views their differing lateral positions influence image location.
HUB_X, CONTACT_X, HUB_Y = 0.895, 0.78, 0.31
AXLE = 1.34


def wheel_marks(front_oblique):
    # Each row has the axle sign, lateral sign, feature, observed u/v and
    # estimated reading uncertainty (px). Contact patches are less precise.
    if front_oblique:
        measured = [
            (1, -1, "hub", 376, 413, 2),
            (-1, -1, "hub", 559, 365, 2),
            (1, -1, "ground", 367, 476, 4),
            (-1, -1, "ground", 551, 410, 4),
            (1, 1, "ground", 113, 455, 7),
        ]
    else:
        measured = [
            (-1, -1, "hub", 255, 389, 2),
            (1, -1, "hub", 65, 357, 2),
            (-1, -1, "ground", 268, 450, 4),
            (1, -1, "ground", 75, 404, 4),
            (-1, 1, "ground", 499, 433, 7),
        ]
    return [
        (
            feature,
            (
                s * (HUB_X if feature == "hub" else CONTACT_X),
                HUB_Y if feature == "hub" else 0,
                a * AXLE,
            ),
            (u, v),
            sigma,
        )
        for a, s, feature, u, v, sigma in measured
    ]


MARKS = {
    "ref-front-three-quarter": wheel_marks(True),
    "ref-rear-three-quarter": wheel_marks(False),
    "ref-front": [
        ("left front contact", (0.78, 0, 1.34), (117, 503), 4),
        ("right front contact", (-0.78, 0, 1.34), (509, 503), 4),
        ("left bumper corner", (0.874, 0.570, 1.984), (74, 385), 5),
        ("right bumper corner", (-0.874, 0.570, 1.984), (552, 385), 5),
        ("roof crown", (0, 1.509, -0.498), (313, 120), 6),
        ("bonnet leading edge", (0, 0.901, 2.037), (313, 311), 8),
        ("windscreen base", (0, 0.985, 0.855), (313, 240), 9),
    ],
    "ref-side": [
        ("front hub", (-HUB_X, HUB_Y, AXLE), (119, 374), 2),
        ("rear hub", (-HUB_X, HUB_Y, -AXLE), (478, 374), 2),
        ("front contact", (-CONTACT_X, 0, AXLE), (119, 415), 3),
        ("rear contact", (-CONTACT_X, 0, -AXLE), (478, 415), 3),
    ],
}


def basis(yaw, pitch):
    yaw, pitch = np.deg2rad([yaw, pitch])
    forward = -np.array([np.sin(yaw) * np.cos(pitch), np.sin(pitch), np.cos(yaw) * np.cos(pitch)])
    right = np.cross([0, 1, 0], forward)
    right /= np.linalg.norm(right)
    return right, np.cross(forward, right), forward


def solve_view(name):
    marks = MARKS[name]
    xyz = np.array([m[1] for m in marks])
    observed = np.array([m[2] for m in marks])
    sigma = np.array([m[3] for m in marks])
    if name == "ref-side":
        right, up, forward = basis(-90, 0)

        # Axles and ground determine all three free orthographic parameters.
        def residual(params):
            scale, cx, cy = params
            return (
                (np.stack([cx + scale * (xyz @ right), cy - scale * (xyz @ up)], axis=1) - observed)
                / sigma[:, None]
            ).ravel()

        scale, cx, cy = least_squares(residual, [134, 300, 415]).x
        target = right * ((SIZE / 2 - cx) / scale) + up * ((cy - SIZE / 2) / scale)
        position = target - 10 * forward
        fitted = np.stack([cx + scale * (xyz @ right), cy - scale * (xyz @ up)], axis=1)
        spec = {
            "position": position.tolist(),
            "target": target.tolist(),
            "fov": 35.0,
            "orthographicSize": SIZE / 2 / scale,
        }
    else:
        first_yaw, yrange = {
            "ref-front": (0, (-0.001, 0.001)),
            "ref-front-three-quarter": (-34, (-70, -12)),
            "ref-rear-three-quarter": (-144, (-168, -105)),
        }[name]

        # Fix roll to zero. Optical axis passes through the crop centre. The
        # last two parameters shift the camera and its target in the image plane.
        def camera(params):
            yaw, pitch, dist, focal, dx, dy = params
            right, up, forward = basis(yaw, pitch)
            target = np.array([0, 0.7, 0]) + dx * right + dy * up
            position = target - forward * dist
            vectors = xyz - position
            depth = vectors @ forward
            fitted = (
                SIZE / 2
                + focal * np.stack([vectors @ right, -(vectors @ up)], axis=1) / depth[:, None]
            )
            return position, target, fitted

        def residual(params):
            return ((camera(params)[2] - observed) / sigma[:, None]).ravel()

        opt = least_squares(
            residual,
            [first_yaw, 6, 8, 1500, 0, 0],
            bounds=([yrange[0], -4, 4, 300, -1, -1], [yrange[1], 26, 40, 10000, 1, 1]),
            max_nfev=3000,
            ftol=1e-13,
            xtol=1e-13,
            gtol=1e-13,
        )
        position, target, fitted = camera(opt.x)
        fov = np.rad2deg(2 * np.arctan(SIZE * 0.5 / opt.x[3]))
        spec = {
            "position": position.tolist(),
            "target": target.tolist(),
            "fov": fov,
            "orthographicSize": 0,
        }
    errors = [float(np.linalg.norm(p - q)) for p, q in zip(observed, fitted)]
    metrics = {
        "rmsLandmarkPx": float(np.sqrt(np.mean(np.square(errors)))),
        "marks": [
            {
                "feature": m[0],
                "world": m[1],
                "reference": m[2],
                "projected": np.round(p, 2).tolist(),
                "errorPx": round(e, 2),
            }
            for m, p, e in zip(marks, fitted, errors)
        ],
    }
    return dict(name=name, **spec), metrics


# The hand-traced outline excludes the cast/contact shadow and includes exterior
# mirrors and tyres. Only pixels within 3 px of this trace can move in GrabCut.
TRACES = {
    "ref-front-three-quarter": """
        18,374 21,370 33,366 33,331 36,317 43,313 69,303 104,294 141,286
        190,277 188,271 188,259 191,256 206,255 234,224 250,207 261,196
        273,192 305,187 350,184 386,183 434,183 486,185 510,188 519,192
        539,216 566,252 596,257 600,259 605,276 607,304 605,310 612,312
        614,316 611,328 602,337 598,347 579,356 577,377 573,392 567,405
        562,409 552,411 537,410 529,408 524,400 521,384 410,418 407,423
        403,442 395,461 386,472 377,476 353,477 343,474 335,465 328,453
        325,439 238,437 152,433 146,445 140,452 129,455 102,456 92,453
        83,446 78,437 74,424 58,422 43,418 37,412 34,402 27,398 22,394
        20,386""",
    "ref-side": """
        21,346 24,343 32,339 32,310 34,304 40,300 60,295 92,290
        129,286 173,282 173,277 177,274 186,271 190,274 190,277 194,275
        222,249 251,222 258,217 272,214 303,213 334,212 385,212 424,213
        446,215 453,218 485,248 514,274 550,276 582,279 596,283 599,291
        602,307 602,327 600,336 609,338 613,342 612,351 608,357 603,360
        600,367 593,370 582,371 578,375 547,379 521,381 519,390 513,401
        505,409 497,413 489,416 467,416 457,412 447,405 440,398 435,390
        431,389 427,386 420,389 175,390 173,387 167,387 163,392 158,397
        151,406 144,410 134,415 122,416 110,416 100,413 90,407 82,397
        77,387 75,380 68,382 45,378 38,376 34,366 29,364 26,361""",
    "ref-rear-three-quarter": """
        24,316 31,313 33,313 33,287 35,278 39,273 50,269 69,264 101,258
        91,257 88,254 88,241 91,237 111,237 116,240 116,246 138,212 157,188
        169,178 178,175 205,171 241,168 285,166 335,165 391,166 426,167
        448,171 457,177 481,204 521,249 554,255 585,260 593,264 599,282
        602,301 601,326 600,336 608,337 613,341 612,353 609,362 601,365
        597,377 580,382 546,389 543,404 538,418 530,427 523,431 509,434
        483,434 475,430 467,418 461,403 461,400 407,402 400,404 396,407
        389,406 384,404 311,407 308,423 302,438 294,447 286,450 262,450
        251,447 243,439 237,427 232,411 229,400 107,374 103,387 98,398
        92,403 70,404 60,400 54,392 50,380 47,358 44,353 40,349 36,340
        29,335 26,329""",
    "ref-front": """
        72,383 75,373 84,366 83,349 83,331 86,310 88,301 95,278
        102,260 113,247 86,246 80,243 79,237 79,225 82,220 88,218
        111,218 117,219 120,224 120,231 122,230 133,201 147,170 160,142
        169,131 179,126 197,123 230,121 272,120 309,119 351,119 389,121
        424,123 440,125 452,130 460,139 473,163 490,199 501,228 504,231
        505,223 509,219 515,218 537,218 544,220 547,223 547,240 544,245
        522,247 511,248 521,261 530,281 538,303 543,323 544,350 543,366
        549,370 554,378 554,389 550,406 545,415 543,417 541,470 539,488
        535,499 530,504 488,505 481,502 478,495 475,458 455,457 449,454
        439,458 401,457 392,460 235,460 221,458 177,457 172,454 165,457
        149,458 148,484 146,497 142,503 134,505 100,505 93,503 89,498
        86,484 84,458 84,415 79,410 75,398""",
}
# Each local read samples a 5 px band. Positive delta = model lower or farther
# right on the sheet. Probes are fixed before reading any Unity output.
PROBES = {
    "ref-front-three-quarter": [
        ("roof", "top", 390),
        ("bonnet", "top", 111),
        ("lower fascia", "bottom", 174),
    ],
    "ref-side": [
        ("roof", "top", 330),
        ("bonnet", "top", 89),
        ("boot", "top", 560),
        ("sill", "bottom", 302),
        ("rear roof slope", "right", 240),
        ("nose edge", "left", 310),
    ],
    "ref-rear-three-quarter": [
        ("roof", "top", 330),
        ("boot", "top", 558),
        ("rear valance", "bottom", 434),
        ("rear roof slope", "right", 210),
    ],
    "ref-front": [
        ("roof", "top", 312),
        ("left bumper", "left", 387),
        ("right bumper", "right", 387),
        ("lower apron", "bottom", 314),
    ],
}
LABELS = {
    "ref-front-three-quarter": "Front three-quarter",
    "ref-side": "Side",
    "ref-rear-three-quarter": "Rear three-quarter",
    "ref-front": "Front",
}


def largest_outline(mask):
    contours, _ = cv2.findContours(mask.astype("uint8"), cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
    if not contours:
        raise ValueError("No exterior outline in mask")
    result = np.zeros(mask.shape, dtype="uint8")
    cv2.drawContours(result, [max(contours, key=cv2.contourArea)], -1, 1, cv2.FILLED)
    return result.astype(bool)


def reference_mask(name, photo):
    trace = np.array([[int(i) for i in p.split(",")] for p in TRACES[name].split()], dtype=np.int32)
    initial = np.zeros((SIZE, SIZE), np.uint8)
    cv2.fillPoly(initial, [trace], 1)
    kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (7, 7))
    seed = np.full(initial.shape, cv2.GC_BGD, dtype=np.uint8)
    seed[cv2.dilate(initial, kernel) > 0] = cv2.GC_PR_BGD
    seed[initial > 0] = cv2.GC_PR_FGD
    seed[cv2.erode(initial, kernel) > 0] = cv2.GC_FGD
    cv2.setRNGSeed(47)
    cv2.grabCut(
        np.ascontiguousarray(photo[:, :, ::-1]),
        seed,
        None,
        np.zeros((1, 65)),
        np.zeros((1, 65)),
        4,
        cv2.GC_INIT_WITH_MASK,
    )
    return largest_outline((seed == cv2.GC_FGD) | (seed == cv2.GC_PR_FGD))


def edge(mask):
    return mask & ~cv2.erode(mask.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(bool)


def exterior_at(mask, direction, at):
    band = mask[:, at - 2 : at + 3].T if direction in ("top", "bottom") else mask[at - 2 : at + 3]
    values = [np.where(line)[0] for line in band if np.any(line)]
    if not values:
        return None
    return int(np.median([v[0] if direction in ("top", "left") else v[-1] for v in values]))


def differences(name, ref, model):
    ref_edge, model_edge = edge(ref), edge(model)

    def distance_to(boundary):
        return cv2.distanceTransform(
            (~boundary).astype(np.uint8), cv2.DIST_L2, cv2.DIST_MASK_PRECISE
        )

    distances = np.r_[distance_to(ref_edge)[model_edge], distance_to(model_edge)[ref_edge]]
    probes = []
    for label, direction, at in PROBES[name]:
        photo, mesh = exterior_at(ref, direction, at), exterior_at(model, direction, at)
        probes.append(
            {
                "feature": label,
                "side": direction,
                "slicePx": at,
                "referencePx": photo,
                "modelPx": mesh,
                "deltaPx": None if mesh is None or photo is None else mesh - photo,
            }
        )
    return {
        "iou": round(float(np.logical_and(ref, model).sum() / np.logical_or(ref, model).sum()), 4),
        "p95BoundaryPx": round(float(np.percentile(distances, 95)), 2),
        "meanBoundaryPx": round(float(distances.mean()), 2),
        "referenceAreaPx": int(ref.sum()),
        "modelAreaPx": int(model.sum()),
        "missingReferencePx": int((ref & ~model).sum()),
        "extraModelPx": int((model & ~ref).sum()),
        "probes": probes,
    }


MISSING = np.array([255, 162, 34])
EXTRA = np.array([35, 209, 233])


def overlay(photo, ref, model):
    neutral = cv2.cvtColor(photo, cv2.COLOR_RGB2GRAY)[:, :, None]
    image = 0.42 * photo + 0.58 * neutral
    for mask, color in [(ref & ~model, MISSING), (model & ~ref, EXTRA)]:
        image[mask] = 0.42 * image[mask] + 0.58 * color
    for mask, color in [(ref, MISSING), (model, EXTRA)]:
        image[edge(mask)] = color
    return Image.fromarray(image.astype(np.uint8))


def font(size, bold=False):
    for path in (
        [r"C:/Windows/Fonts/segoeuib.ttf", "DejaVuSans-Bold.ttf"]
        if bold
        else [r"C:/Windows/Fonts/segoeui.ttf", "DejaVuSans.ttf"]
    ):
        try:
            return ImageFont.truetype(path, size)
        except OSError:
            continue
    return ImageFont.load_default(size=size)


def comparison_plate(tiles, metrics):
    plate = Image.new("RGB", (1302, 1114), (23, 28, 34))
    draw = ImageDraw.Draw(plate)
    draw.text((16, 11), "Ashford 64  /  Stage 0.1 silhouette fit", font=font(28, True), fill="white")
    draw.text((17, 54), "Reference only", font=font(17, True), fill=tuple(MISSING))
    draw.text((164, 54), "Unity only", font=font(17, True), fill=tuple(EXTRA))
    draw.text(
        (280, 54),
        "Measured in each 627 px reference crop. Tinted areas show the disagreement.",
        font=font(17),
        fill="#dbe3ef",
    )
    for i, (name, tile) in enumerate(tiles.items()):
        x, y = 16 + (i % 2) * 643, 93 + (i // 2) * 489
        m = metrics[name]
        draw.text((x, y), LABELS[name], font=font(20, True), fill="white")
        draw.text(
            (x + 224, y + 3),
            f"IoU {m['iou']:.3f}     Outline P95 {m['p95BoundaryPx']:.1f} px     Fit RMS {m['rmsLandmarkPx']:.1f} px",
            font=font(15),
            fill="#dbe3ef",
        )
        # Keep the native horizontal and vertical scales identical.
        plate.paste(tile.crop((0, 105, 627, 521)), (x, y + 33))
        offsets = {
            "ref-front-three-quarter": ["bonnet", "lower fascia"],
            "ref-side": ["rear roof slope", "nose edge"],
            "ref-rear-three-quarter": ["rear roof slope", "rear valance"],
            "ref-front": ["roof", "lower apron"],
        }
        readings = []
        for number, key in enumerate(offsets[name], 1):
            probe = next(p for p in m["probes"] if p["feature"] == key)
            delta = probe["deltaPx"]
            if delta is None:
                continue
            direction = (
                ("right" if delta > 0 else "left")
                if probe["side"] in ("left", "right")
                else ("lower" if delta > 0 else "higher")
            )
            readings.append(
                f"{number}. {key} {abs(delta)} px {direction}"
                if delta
                else f"{number}. {key} aligned"
            )
            px, py = probe["slicePx"], (probe["referencePx"] + probe["modelPx"]) / 2
            if probe["side"] in ("left", "right"):
                px, py = py, px
            px, py = int(x + px), int(y + 33 + py - 105)
            dx = 25 if px < x + 315 else -25
            dy = 19 if py < y + 62 else -20
            cx, cy = px + dx, py + dy
            draw.line((px, py, cx, cy), fill="#232c36", width=3)
            draw.line((px, py, cx, cy), fill="white", width=1)
            draw.ellipse((cx - 9, cy - 9, cx + 9, cy + 9), fill="#26313b", outline="white", width=1)
            draw.text((cx, cy - 1), str(number), anchor="mm", font=font(12, True), fill="white")
        draw.text(
            (x, y + 454), "Unity " + "    /    ".join(readings), font=font(16), fill="#dbe3ef"
        )
    draw.text(
        (16, 1079),
        "The cameras are frozen. Fit RMS measures the original calibration landmarks. The front fit includes roof, bonnet and bumper marks.",
        font=font(17),
        fill="#dbe3ef",
    )
    return plate


def registration_plate(rows):
    width, height, margin = 464, 309, 16
    plate = Image.new("RGB", (3 * width + 4 * margin, 4 * (height + 34) + 96), (23, 28, 34))
    draw = ImageDraw.Draw(plate)
    draw.text((margin, 8), "Ashford 64  /  Stage 0.1 image registration", font=font(27, True), fill="white")
    for i, label in enumerate(
        ("Supplied reference", "Unity clay render", "50% Unity over reference")
    ):
        draw.text((margin + i * (width + margin), 56), label, font=font(18, True), fill="#dbe3ef")
    for i, (name, panels) in enumerate(rows.items()):
        y = 91 + i * (height + 34)
        draw.text((margin, y), LABELS[name], font=font(16, True), fill="white")
        for j, panel in enumerate(panels):
            crop = Image.fromarray(panel).crop((0, 105, 627, 523))
            plate.paste(
                crop.resize((width, height), Image.Resampling.LANCZOS),
                (margin + j * (width + margin), y + 28),
            )
    return plate


def run_comparison(metrics, views):
    photo = Image.open(REFERENCE).convert("RGB")
    tiles, rows = {}, {}
    OUT.mkdir(parents=True, exist_ok=True)
    for name, (x, y) in CROPS.items():
        crop = np.array(photo.crop((x, y, x + SIZE, y + SIZE)))
        ref = reference_mask(name, crop)
        raw = Image.open(OUT / f"{name}-mask.png").convert("L")
        if raw.size != (SIZE, SIZE):
            raise ValueError(f"{name}: expected 627 x 627 Unity mask, got {raw.size}")
        model = largest_outline(np.asarray(raw) > 127)
        render = np.array(Image.open(OUT / f"{name}.png").convert("RGB"))
        if render.shape != crop.shape or np.max(np.ptp(render, axis=(0, 1))) < 4:
            raise ValueError(f"{name}: Unity material render is blank or the wrong size")
        mixed = crop.copy()
        mixed[model] = np.rint(0.5 * crop[model] + 0.5 * render[model]).astype(np.uint8)
        rows[name] = (crop, render, mixed)
        metrics[name].update(differences(name, ref, model))
        tiles[name] = overlay(crop, ref, model)
        tiles[name].save(OUT / f"{name}-difference.png")
    comparison_plate(tiles, metrics).save(OUT / "Reference-fit.png")
    registration_plate(rows).save(OUT / "Reference-registration.png")
    inputs = [REFERENCE] + [
        OUT / f"{name}{suffix}.png" for name in CROPS for suffix in ("", "-mask")
    ]
    hashes = {
        path.relative_to(PROJECT).as_posix(): hashlib.sha256(path.read_bytes()).hexdigest()
        for path in inputs
    }
    report = {
        "inputSha256": hashes,
        "reference": str(REFERENCE.relative_to(PROJECT)).replace("\\", "/"),
        "frameSize": [SIZE, SIZE],
        "cameraOrigin": "Unity; +Y up, +Z car nose; targets are look-at positions",
        "maskMethod": "Exterior filled silhouette of the largest component. Reference manually seeded, 3 px GrabCut search band. Cast shadow excluded. Unity white-on-black render thresholded at 127.",
        "alignment": "Side orthographic, wheelbase and hub/contact heights. Three-quarters perspective from two near hubs and three tyre contacts. Front perspective from tyre contacts, front bumper strip corners, roof crown and bonnet/cowl marks.",
        "uncertainty": "Cameras and calibration landmarks frozen before the final body-shape revision. Fit RMS describes those original landmarks. Front focal length, pitch and depth are weakly constrained. Hub positions, positions of occluded patch centroids and front body marks approximate. Fitted landmarks are not independent validation.",
        "distance": "P95 and mean of pooled bidirectional Euclidean distances between exterior boundary pixels, in native 627-pixel crops. Probe delta is Unity minus reference pixel coordinate (+right/+down); area IoU is intersection/union.",
        "views": [dict(camera=views[name], **metrics[name]) for name in CROPS],
    }
    (OUT / "Reference-fit.json").write_text(json.dumps(report, indent=2), encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--cameras", type=Path, help="Write Unity camera specification to this path"
    )
    parser.add_argument(
        "--compare",
        action="store_true",
        help="Read the Unity masks and write comparison images/metrics",
    )
    args = parser.parse_args()
    views, metrics = {}, {}
    for name in CROPS:
        views[name], metrics[name] = solve_view(name)
    if args.cameras:
        args.cameras.parent.mkdir(parents=True, exist_ok=True)
        args.cameras.write_text(json.dumps({"views": list(views.values())}, indent=2))
    if args.compare:
        run_comparison(metrics, views)
    print(
        json.dumps(
            {
                name: {k: v for k, v in data.items() if k != "marks"}
                for name, data in metrics.items()
            },
            indent=2,
        )
    )


if __name__ == "__main__":
    main()
