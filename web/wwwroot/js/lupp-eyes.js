// Read the two centres together before either flight updates the camera.
// The line between them gives the eye layer's current rotation and scale,
// including the paper plane's CSS sway.
export function pilotEyes(pilot) {
    const layer = pilot.querySelector(".eyes");
    const pupils = [...layer.querySelectorAll(".pupil")];
    let mouseX, mouseY;

    function paint() {
        if (layer.hidden) return;
        const [left,right] = pupils.map(pupil => pupil.parentElement.getBoundingClientRect());
        const ax = right.x-left.x, ay = right.y-left.y;
        const span = Math.hypot(ax,ay);
        if (!span) return;
        const cos = ax/span, sin = ay/span;
        for (const [i,eye] of [left,right].entries()) {
            const dx = mouseX-eye.x-eye.width/2, dy = mouseY-eye.y-eye.height/2;
            // Ease towards the centre up close. At a distance, stop half a
            // pupil-width from centre, keeping the whole pupil inside the eye.
            const amount = 50/Math.max(1.35*span,Math.hypot(dx,dy));
            const x = (dx*cos+dy*sin)*amount, y = (dy*cos-dx*sin)*amount;
            pupils[i].style.transform = `translate(${x}%,${y}%)`;
        }
    }

    return {
        follow(e) {
            mouseX = e.clientX;
            mouseY = e.clientY;
            layer.hidden = false;
        },
        reset() { layer.hidden = true; },
        paint
    };
}
