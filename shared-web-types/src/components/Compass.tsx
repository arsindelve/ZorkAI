import React, {useEffect, useState} from 'react';
import {Mixpanel} from '../utils/Mixpanel';
import {Direction} from '../Directions';
import KeyboardArrowUpIcon from '@mui/icons-material/KeyboardArrowUp';
import KeyboardArrowDownIcon from '@mui/icons-material/KeyboardArrowDown';

// Shared compass rose used by every web client. It is fully theme-agnostic: all
// colors are read from --compass-* CSS custom properties (with sane fallbacks) that
// each client defines in its own :root, so the same component can wear each game's
// palette. All compass CSS — including the @property/@keyframes/pulse-driver/ping
// animations — ships with the component (see COMPASS_STYLES) so it is self-contained
// and portable; a client only supplies the palette variables.
//
// The <style> is rendered in the component BODY (a plain HTML <style>), not inside
// the SVG's <defs>. Several rules target elements OUTSIDE the SVG — the
// .compass-pulse-driver wrapper and the .vbtn-ping buttons — and one registers a
// custom property (@property --compass-pulse). A <style> nested in inline SVG can't
// reliably match outside elements or register properties document-wide; a body-level
// <style> applies to the whole document, so the synchronized pulse actually runs.

const COMPASS_STYLES = `
.cls-1 { fill: var(--compass-idle-fill, #4d4d4d); transition: fill 0.2s; opacity: var(--compass-idle-opacity, 1); }
.cls-1.highlight { fill: color-mix(in srgb, var(--compass-accent, #84cc16) 60%, transparent); }
.cls-1.available { fill: var(--compass-accent, #84cc16); opacity: var(--compass-pulse); }
.cls-1.available:hover { opacity: 1; fill: var(--compass-accent-hover, #a3e635); }
[data-ping="North"] #North, [data-ping="South"] #South, [data-ping="East"] #East, [data-ping="West"] #West, [data-ping="NorthEast"] #NorthEast, [data-ping="NorthWest"] #NorthWest, [data-ping="SouthEast"] #SouthEast, [data-ping="SouthWest"] #SouthWest { animation: compassPing 0.6s ease-out; }
.compass-ring { fill: none; stroke: color-mix(in srgb, var(--compass-accent, #84cc16) 38%, transparent); stroke-width: 0.8; }
.compass-label { fill: var(--compass-label-color, rgba(214, 211, 209, 0.7)); font-size: 7px; font-weight: bold; font-family: monospace; text-anchor: middle; dominant-baseline: central; }

/* One driver animates the shared --compass-pulse so every available wedge and the
   up/down controls pulse on a single synchronized timeline. */
@property --compass-pulse { syntax: '<number>'; inherits: true; initial-value: 1; }
@keyframes compassPulse { 0%, 100% { --compass-pulse: 0.45; } 50% { --compass-pulse: 1; } }
.compass-pulse-driver { animation: compassPulse 1.4s ease-in-out infinite; }

/* Brief "ping" flash on the wedge/control for the direction the player just moved. */
@keyframes compassPing { 0% { filter: brightness(1); } 35% { filter: brightness(2.5); } 100% { filter: brightness(1); } }
@keyframes compassBtnPing { 0%, 100% { transform: scale(1); filter: brightness(1); } 35% { transform: scale(1.18); filter: brightness(1.7); } }
.vbtn-ping { animation: compassBtnPing 0.6s ease-out; }
`;

// Maps a typed/clicked command to the SVG wedge id ("North".."SouthWest") or the
// vertical control id ("up"/"down"), so the matching control can flash when the
// player moves. Returns null for non-movement commands.
export const parseMoveDirection = (input: string): string | null => {
    const c = (input ?? '')
        .trim()
        .toLowerCase()
        .replace(/^go\s+/, '');
    const map: Record<string, string> = {
        n: 'North',
        north: 'North',
        s: 'South',
        south: 'South',
        e: 'East',
        east: 'East',
        w: 'West',
        west: 'West',
        ne: 'NorthEast',
        northeast: 'NorthEast',
        nw: 'NorthWest',
        northwest: 'NorthWest',
        se: 'SouthEast',
        southeast: 'SouthEast',
        sw: 'SouthWest',
        southwest: 'SouthWest',
        u: 'up',
        up: 'up',
        d: 'down',
        down: 'down',
    };
    return map[c] ?? null;
};

interface CompassProps extends React.HTMLAttributes<HTMLDivElement> {
    onCompassClick?: (direction: string) => void; // Callback with the chosen direction
    exits?: string[]; // Available exits (string indices into the Direction map)
    pingMove?: {id: string; nonce: number}; // Direction the player just moved (flashes that control)
}

// Forwards its ref to the outer box, so a client can measure the compass it positions
// (see useCompassFit).
const Compass = React.forwardRef<HTMLDivElement, CompassProps>(function Compass(
    {onCompassClick, exits = [], className, pingMove, ...rest},
    ref,
) {
    // Briefly flash the control for the direction just moved.
    const [pinging, setPinging] = useState<string | null>(null);
    useEffect(() => {
        if (!pingMove || !pingMove.id) return;
        setPinging(pingMove.id);
        const timer = window.setTimeout(() => setPinging(null), 600);
        return () => window.clearTimeout(timer);
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [pingMove?.nonce]);

    // Function to check if a direction is available
    const isDirectionAvailable = (directionId: string): boolean => {
        // Map SVG IDs to Direction enum values
        const directionMap: Record<string, Direction> = {
            North: Direction.North,
            South: Direction.South,
            East: Direction.East,
            West: Direction.West,
            NorthEast: Direction.Northeast,
            NorthWest: Direction.Northwest,
            SouthEast: Direction.Southeast,
            SouthWest: Direction.Southwest,
        };

        // Get the Direction enum value for this ID
        const directionValue = directionMap[directionId];

        // Map integer indices to Direction enum values
        const directionIndexMap: Record<number, Direction> = {
            0: Direction.North,
            1: Direction.South,
            2: Direction.East,
            3: Direction.West,
            4: Direction.Northeast,
            5: Direction.Northwest,
            6: Direction.Southwest,
            7: Direction.Southeast,
            8: Direction.In,
            9: Direction.Out,
            10: Direction.Up,
            11: Direction.Down,
        };

        // Convert exits from strings to integers and map to Direction enum values
        const availableDirections = exits.map((exit) => {
            const exitIndex = parseInt(exit, 10);
            return directionIndexMap[exitIndex];
        });

        // Check if this direction is in the available directions
        return availableDirections.includes(directionValue);
    };
    const handleClick = (event: React.MouseEvent<SVGSVGElement, MouseEvent>) => {
        if (!onCompassClick) return;

        // Stop event propagation to prevent ClickableText from handling this click
        event.stopPropagation();
        event.preventDefault();

        // Get the bounding box for the SVG
        const rect = event.currentTarget.getBoundingClientRect();

        // Find the center of the SVG
        const cx = rect.width / 2;
        const cy = rect.height / 2;

        // Mouse click coordinates relative to the SVG
        const x = event.clientX - rect.left;
        const y = event.clientY - rect.top;

        // Vector from center
        const dx = x - cx;
        const dy = cy - y; // Note: Invert y-axis for SVG coordinate system

        // Calculate angle in radians and convert to degrees
        const angleRad = Math.atan2(dy, dx);
        const angleDeg = (angleRad * 180) / Math.PI;

        // Adjust to compass degrees (0° = North, 90° = East, etc.)
        const compassAngle = (90 - angleDeg + 360) % 360;

        const direction = getClosestDirection(compassAngle);

        Mixpanel.track('Click Compass', {
            direction: direction,
        });

        // Emit the angle to the callback
        onCompassClick(direction);
    };

    function getClosestDirection(degrees: number): string {
        // Define the 8 compass directions
        const directions = [
            'North', // 0° (or 360°)
            'Northeast', // 45°
            'East', // 90°
            'Southeast', // 135°
            'South', // 180°
            'Southwest', // 225°
            'West', // 270°
            'Northwest', // 315°
        ];

        // Each direction covers a range of 45° (360° divided by 8 segments).
        const segmentSize = 360 / directions.length;

        // Calculate the closest index for the given degrees
        const index = Math.round(degrees / segmentSize) % directions.length;

        // Return the corresponding direction
        return directions[index];
    }

    // Up/Down are not angular, so they get discrete controls beside the rose rather
    // than wedges. Indices: 10 = Up, 11 = Down (see directionIndexMap above).
    const exitIndices = exits.map((exit) => parseInt(exit, 10));
    const upAvailable = exitIndices.includes(10);
    const downAvailable = exitIndices.includes(11);

    const handleVerticalClick = (event: React.MouseEvent<HTMLButtonElement>, direction: string) => {
        event.stopPropagation();
        if (!onCompassClick) return;
        Mixpanel.track('Click Compass', {direction});
        onCompassClick(direction);
    };

    // Both controls are always rendered (disabled + dimmed when not an exit) so the
    // dial stays balanced/centered and the up/down affordance is always discoverable.
    // Colors come from the client-supplied --compass-* palette (fallbacks are neutral).
    const verticalButtonStyle = (available: boolean): React.CSSProperties => ({
        borderColor: available
            ? 'var(--compass-accent, #84cc16)'
            : 'color-mix(in srgb, var(--compass-btn-idle, #d6d3d1) 18%, transparent)',
        color: available
            ? 'var(--compass-btn-text, #ecfccb)'
            : 'color-mix(in srgb, var(--compass-btn-idle, #d6d3d1) 28%, transparent)',
        background: available
            ? 'color-mix(in srgb, var(--compass-accent, #84cc16) 18%, transparent)'
            : 'transparent',
        opacity: available ? 'var(--compass-pulse)' : undefined,
        cursor: available ? 'pointer' : 'default',
    });

    return (
        <div ref={ref} className={className} {...rest}>
            {/* Body-level <style> (see COMPASS_STYLES) so its rules reach elements
                outside the SVG — the pulse driver and the up/down buttons. */}
            <style>{COMPASS_STYLES}</style>
            {/* The rose stays pinned to the right edge; the Up/Down lift grows to its
                left so appearing/disappearing controls never shift the rose.
                compass-pulse-driver runs the single animation that all available
                wedges/controls read via --compass-pulse, keeping them in sync. */}
            <div className="flex items-center gap-1.5 compass-pulse-driver">
                <div className="flex flex-col gap-1.5">
                    <button
                        type="button"
                        aria-label="up"
                        data-testid="compass-up"
                        disabled={!upAvailable}
                        onClick={(e) => handleVerticalClick(e, 'up')}
                        className={`flex items-center justify-center w-9 h-9 rounded-md border-2 cursor-pointer transition-all ${pinging === 'up' ? 'vbtn-ping' : ''}`}
                        style={verticalButtonStyle(upAvailable)}
                    >
                        <KeyboardArrowUpIcon fontSize="small" />
                    </button>
                    <button
                        type="button"
                        aria-label="down"
                        data-testid="compass-down"
                        disabled={!downAvailable}
                        onClick={(e) => handleVerticalClick(e, 'down')}
                        className={`flex items-center justify-center w-9 h-9 rounded-md border-2 cursor-pointer transition-all ${pinging === 'down' ? 'vbtn-ping' : ''}`}
                        style={verticalButtonStyle(downAvailable)}
                    >
                        <KeyboardArrowDownIcon fontSize="small" />
                    </button>
                </div>

                <svg
                    xmlns="http://www.w3.org/2000/svg"
                    version="1.1"
                    id="Layer_1"
                    data-name="Layer 1"
                    data-testid="compass-rose"
                    data-ping={
                        pinging && pinging !== 'up' && pinging !== 'down' ? pinging : undefined
                    }
                    viewBox="-10 -10 70.4 70.4"
                    className="cursor-pointer w-36 lg:w-44 h-auto"
                    onClick={handleClick}
                >
                    {/* Background rectangle to catch all clicks (covers the padded viewBox) */}
                    <rect
                        x="-10"
                        y="-10"
                        width="70.4"
                        height="70.4"
                        fill="transparent"
                        style={{pointerEvents: 'all'}}
                    />

                    {/* Framing ring just outside the wedge tips so the dial reads as a compass */}
                    <circle
                        className="compass-ring"
                        cx="25.2"
                        cy="25.2"
                        r="27"
                        style={{pointerEvents: 'none'}}
                    />

                    {/* compass wedges */}
                    <polygon
                        id="West"
                        className={`cls-1 ${isDirectionAvailable('West') ? 'available' : ''}`}
                        points="25.2 25.2 13.56 21.76 0 25.2 13.56 28.65 25.2 25.2"
                    />
                    <polygon
                        id="East"
                        className={`cls-1 ${isDirectionAvailable('East') ? 'available' : ''}`}
                        points="50.4 25.2 38.76 21.76 25.2 25.2 38.76 28.65 50.4 25.2"
                    />
                    <polygon
                        id="North"
                        className={`cls-1 ${isDirectionAvailable('North') ? 'available' : ''}`}
                        points="25.2 0 21.76 11.64 25.2 25.2 28.65 11.64 25.2 0"
                    />
                    <polygon
                        id="South"
                        className={`cls-1 ${isDirectionAvailable('South') ? 'available' : ''}`}
                        points="25.2 25.2 21.76 36.84 25.2 50.4 28.65 36.84 25.2 25.2"
                    />
                    <polygon
                        id="NorthEast"
                        className={`cls-1 ${isDirectionAvailable('NorthEast') ? 'available' : ''}`}
                        points="36.06 14.35 29.45 17.76 25.2 25.2 32.64 20.96 36.06 14.35"
                    />
                    <polygon
                        id="NorthWest"
                        className={`cls-1 ${isDirectionAvailable('NorthWest') ? 'available' : ''}`}
                        points="25.2 25.2 21.78 18.59 14.35 14.35 18.59 21.78 25.2 25.2"
                    />
                    <polygon
                        id="SouthEast"
                        className={`cls-1 ${isDirectionAvailable('SouthEast') ? 'available' : ''}`}
                        points="25.2 25.2 28.62 31.81 36.06 36.06 31.81 28.62 25.2 25.2"
                    />
                    <polygon
                        id="SouthWest"
                        className={`cls-1 ${isDirectionAvailable('SouthWest') ? 'available' : ''}`}
                        points="14.35 36.06 20.96 32.64 25.2 25.2 17.76 29.44 14.35 36.06"
                    />

                    {/* Cardinal labels in the padded margin outside the dial
                        (decorative; clicks fall through) */}
                    <g style={{pointerEvents: 'none'}}>
                        <text className="compass-label" x="25.2" y="-5.8">
                            N
                        </text>
                        <text className="compass-label" x="56.2" y="25.2">
                            E
                        </text>
                        <text className="compass-label" x="25.2" y="56.2">
                            S
                        </text>
                        <text className="compass-label" x="-5.8" y="25.2">
                            W
                        </text>
                    </g>
                </svg>
            </div>
        </div>
    );
});

export default Compass;
