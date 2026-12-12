"""To lydløse diagrammer til LUP Slides. Kør fra repoets rod med Manim CE.

python -m manim --config_file tools/manim/manim.cfg --media_dir .tools/manim \
    -r 1600,900 tools/manim/scenes/regression_slides.py RegressionFit RegressionDescent

For hvert klip: brug ffmpeg -i <klip> -c copy -movflags +faststart <navn>.mp4
og ffmpeg -sseof -0.2 -i <klip> -frames:v 1 -quality 94 <navn>.webp.
"""

from math import pi
from statistics import mean

import manimpango
from manim import (
    DOWN, LEFT, RIGHT, UP, Axes, Create, DashedLine, Dot, FadeIn,
    LaggedStart, Line, Scene, Text, VGroup, ValueTracker, always_redraw,
)

from lineaer_regression import BEST, FIRST, TRAIN, estimate, mse, number


PAPER = "#102e2a"
INK = "#fff9eb"
MINT = "#8bf0bb"
CORAL = "#ff937c"
GOLD = "#ffcf65"
GRID = "#34534e"
AXIS = "#93b9ae"
FONT = "Arial" if "Arial" in manimpango.list_fonts() else "Liberation Sans"
X_MEAN = mean(x for x, _ in TRAIN)
Y_MEAN = mean(y for _, y in TRAIN)
X_VARIANCE = mean((x - X_MEAN) ** 2 for x, _ in TRAIN)


def label(text, size=30, color=INK, bold=False):
    return Text(text, font=FONT, font_size=size, color=color,
                weight="BOLD" if bold else "NORMAL")


class Plot(Scene):
    """Fælles skala og margener til et 16:9-udsnit i afspilleren."""

    def chart(self, x_range, y_range, xticks, yticks, xlabel, ylabel):
        self.camera.background_color = PAPER
        axes = Axes(
            x_range=x_range, y_range=y_range, x_length=11.45, y_length=5.1,
            axis_config={"include_tip": False, "include_ticks": False,
                         "color": AXIS, "stroke_width": 2.6},
        ).move_to(RIGHT * 0.62 + UP * 0.10)
        point = axes.c2p
        x0, x1, _ = x_range
        y0, y1, _ = y_range
        grid = VGroup()
        for x, tick in xticks:
            grid.add(Line(point(x, y0), point(x, y1), color=GRID, stroke_width=2),
                     label(tick).next_to(point(x, y0), DOWN, buff=0.16))
        for y, tick in yticks:
            grid.add(Line(point(x0, y), point(x1, y), color=GRID, stroke_width=2),
                     label(tick).next_to(point(x0, y), LEFT, buff=0.19))
        self.add(grid, axes, label(ylabel, 30, AXIS, True).rotate(pi / 2)
                 .move_to(LEFT * 6.63 + UP * 0.1),
                 label(xlabel, 30, AXIS, True).move_to(RIGHT * 0.62 + DOWN * 3.48))
        return axes


class RegressionFit(Plot):
    def construct(self):
        axes = self.chart(
            (30, 130, 20), (0.65, 3.15, 0.5),
            [(x, str(x)) for x, _ in TRAIN],
            [(y, number(y, 1)) for y in (1, 1.5, 2, 2.5, 3)],
            "Areal (m²)", "Pris (mio. kr.)",
        )
        point = axes.c2p
        t = ValueTracker(0)

        def model():
            # Brug altid de viste koefficienter til linjen og dens MSE.
            b = round(FIRST[1] + t.get_value() * (BEST[1] - FIRST[1]), 4)
            return Y_MEAN - X_MEAN * b, b

        def prediction(x):
            return point(x, estimate(model(), x))

        def readout():
            a, b = model()
            return VGroup(
                label(f"ŷ = {number(a, 3)} + {number(b, 4)} x", 41, GOLD, True)
                .move_to(LEFT * 2.98 + UP * 3.35),
                label(f"MSE = {number(mse((a, b), TRAIN), 4)}", 41, INK, True)
                .move_to(RIGHT * 3.61 + UP * 3.35),
            )

        samples = VGroup(*(Dot(point(x, y), radius=0.103, color=MINT,
                               stroke_color=PAPER, stroke_width=2.5)
                           for x, y in TRAIN)).set_z_index(3)
        fit = always_redraw(lambda: Line(prediction(30), prediction(130),
                                         stroke_width=6, color=GOLD))
        residuals = VGroup(*(
            always_redraw(lambda x=x, y=y: Line(point(x, y), prediction(x),
                                                color=CORAL, stroke_width=8))
            for x, y in TRAIN
        ))
        self.add(samples, fit, always_redraw(readout))
        self.wait(0.55)
        self.play(LaggedStart(*(Create(r) for r in residuals), lag_ratio=0.32),
                  run_time=1.15)
        self.wait(0.6)
        self.play(t.animate.set_value(1), run_time=3.65)
        self.wait(1.25)


class RegressionDescent(Plot):
    def construct(self):
        axes = self.chart(
            (0.009, 0.033, 0.001), (0.015, 0.135, 0.02),
            [(x, number(x, 3)) for x in (0.010, 0.015, 0.021, 0.027, 0.032)],
            [(y, number(y, 2)) for y in (0.04, 0.06, 0.08, 0.10, 0.12)],
            "Hældning b", "MSE",
        )
        _, optimum = BEST

        def loss(b):
            return mse((Y_MEAN - b * X_MEAN, b), TRAIN)

        def point(b):
            return axes.c2p(b, loss(b))

        def readout(b):
            return VGroup(
                label(f"b = {number(b, 5)}", 38, MINT, True)
                .move_to(LEFT * 0.96 + UP * 3.35),
                label(f"MSE = {number(loss(b), 4)}", 38, INK, True)
                .move_to(RIGHT * 4 + UP * 3.35),
            )

        b = ValueTracker(0.010)
        curve = axes.plot(loss, x_range=(0.0095, 0.0325, 0.0002), color=GOLD,
                          stroke_width=6)
        marker = always_redraw(lambda: Dot(
            point(b.get_value()), radius=0.14, color=MINT,
            stroke_width=3, stroke_color=PAPER).set_z_index(3))
        minimum = VGroup(
            DashedLine(point(optimum), axes.c2p(optimum, 0.070),
                       dash_length=0.1, color=GOLD, stroke_width=3),
            Dot(point(optimum), radius=0.088, color=GOLD),
            label("Minimum", 29, GOLD, True).move_to(axes.c2p(optimum, 0.086)),
            label(number(loss(optimum), 4), 35, GOLD, True)
            .move_to(axes.c2p(optimum, 0.075)),
        )

        def step_label(step):
            return label(f"Trin {step}", 38, INK, True).move_to(LEFT * 5.13 + UP * 3.35)

        header = step_label(0)
        self.add(curve, header, marker, always_redraw(lambda: readout(b.get_value())))
        self.play(FadeIn(minimum), run_time=0.55)
        self.wait(0.6)
        for step in range(1, 7):
            current = b.get_value()
            gradient = 2 * X_VARIANCE * (current - optimum)
            self.add(Dot(point(current), radius=0.069, color=MINT))
            self.play(b.animate.set_value(current - 0.00025 * gradient),
                      run_time=0.72 if step <= 2 else 0.48)
            self.remove(header)
            header = step_label(step)
            self.add(header)
            self.wait(0.5)
        self.wait(1)
