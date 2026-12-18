import {RefObject, useLayoutEffect, useState} from 'react';
import {COMPASS_SIZE_SCALE} from '../preferences/CompassPreferences';

// The compass floats over the top-right of the transcript, but its height is fixed by its
// own content, not by the window. On a short desktop window the transcript gets shorter
// than the compass, which then runs out of the bottom of the transcript and over the
// command line. This fits the compass to the room it actually has: the player's chosen
// size is the most it is ever drawn at, a short transcript scales it down below that, and
// when even the smallest size would not fit it is hidden.

/**
 * The smallest scale the compass is drawn at when it is shrunk to fit: the smallest size a
 * player can pick. Below that the up/down controls get too small to hit reliably, so the
 * compass is hidden instead (typing a direction always works).
 */
export const MIN_COMPASS_FIT_SCALE = Math.min(...Object.values(COMPASS_SIZE_SCALE));

export interface CompassFitMeasurements {
    /** The player's chosen scale - compassScale(compassSize). Never exceeded. */
    preferredScale: number;
    /**
     * The compass box's height before scaling (offsetHeight, which a transform does not
     * change). 0 when nothing is laid out: jsdom, or the compass is display:none on mobile.
     */
    naturalHeight: number;
    /** Top and bottom edges of the panel the compass floats over (the transcript). */
    panelTop: number;
    panelBottom: number;
    /**
     * The compass's top edge. It is scaled from its top-right corner, so scaling never
     * moves this edge - only the bottom one.
     */
    compassTop: number;
}

/**
 * The scale to draw the compass at, or null when it does not fit even at
 * MIN_COMPASS_FIT_SCALE and should be hidden. The gap left below the compass mirrors its
 * gap from the top of the panel, so a shrunk compass sits in the corner the same way a
 * full-size one does.
 */
export function fitCompassScale({
    preferredScale,
    naturalHeight,
    panelTop,
    panelBottom,
    compassTop,
}: CompassFitMeasurements): number | null {
    // Nothing laid out to measure, so there is nothing to fit to: leave the choice alone.
    if (naturalHeight <= 0 || panelBottom <= panelTop) return preferredScale;

    const inset = Math.max(0, compassTop - panelTop);
    const room = panelBottom - inset - compassTop;
    const scale = Math.min(preferredScale, room / naturalHeight);
    return scale >= MIN_COMPASS_FIT_SCALE ? scale : null;
}

export interface CompassFit {
    /** Pass as the compass's ref. A callback, so a compass that mounts later is still seen. */
    compassRef: (element: HTMLElement | null) => void;
    /** The scale to draw the compass at. */
    scale: number;
    /**
     * True when the compass does not fit at all. Hide it with visibility rather than by
     * unmounting it, so it can still be measured and comes back when the window grows.
     */
    hidden: boolean;
}

/**
 * Keeps the compass inside the panel it floats over (see the note at the top of the file).
 * Re-measures when the panel or the compass is resized - window resizes, the header
 * reflowing, the compass's own breakpoint widths - and when the chosen size changes.
 */
export function useCompassFit(
    panelRef: RefObject<HTMLElement | null>,
    preferredScale: number,
): CompassFit {
    const [compass, setCompass] = useState<HTMLElement | null>(null);
    const [fitted, setFitted] = useState<number | null>(preferredScale);

    // A layout effect, so the fitted size is applied before the browser paints and an
    // oversized compass never flashes over the command line.
    useLayoutEffect(() => {
        const panel = panelRef.current;
        if (!panel || !compass) {
            setFitted(preferredScale);
            return;
        }

        const measure = () => {
            const panelBox = panel.getBoundingClientRect();
            setFitted(
                fitCompassScale({
                    preferredScale,
                    naturalHeight: compass.offsetHeight,
                    panelTop: panelBox.top,
                    panelBottom: panelBox.bottom,
                    compassTop: compass.getBoundingClientRect().top,
                }),
            );
        };
        measure();

        // A transform or visibility change does not resize either box, so applying the
        // result here never re-triggers the observer.
        const observer =
            typeof ResizeObserver === 'undefined' ? undefined : new ResizeObserver(measure);
        observer?.observe(panel);
        observer?.observe(compass);
        window.addEventListener('resize', measure);
        return () => {
            observer?.disconnect();
            window.removeEventListener('resize', measure);
        };
    }, [panelRef, compass, preferredScale]);

    return {
        compassRef: setCompass,
        scale: fitted ?? preferredScale,
        hidden: fitted === null,
    };
}
