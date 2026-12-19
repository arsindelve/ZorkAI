import React, {useState} from 'react';
import Dialog from '@mui/material/Dialog';
import RecordVoiceOverIcon from '@mui/icons-material/RecordVoiceOver';
import LandscapeIcon from '@mui/icons-material/Landscape';
import {useGameContext} from '../context/GameContext';
import {
    TRANSCRIPT_FONT_SCALE,
    TRANSCRIPT_FONT_SIZE_LABELS,
    TRANSCRIPT_FONT_SIZES,
    isTranscriptFontSize,
    transcriptFontSizePx,
} from '../preferences/TranscriptFontSize';
import {
    TRANSCRIPT_FONTS,
    TRANSCRIPT_FONT_LABELS,
    TRANSCRIPT_FONT_STACKS,
    isTranscriptFont,
} from '../preferences/TranscriptFont';
import {
    TRANSCRIPT_LINE_SPACINGS,
    TRANSCRIPT_LINE_SPACING_LABELS,
    isTranscriptLineSpacing,
    transcriptLineHeight,
} from '../preferences/TranscriptLineSpacing';
import {
    TRANSCRIPT_MARKERS,
    TRANSCRIPT_MARKER_LABELS,
    formatTranscriptMarker,
    isTranscriptMarker,
} from '../preferences/TranscriptMarker';
import {COMPASS_SIZE_LABELS, COMPASS_SIZES, isCompassSize} from '../preferences/CompassPreferences';

// Ships its own CSS, the way <Compass> does: the palette comes from --pref-* custom
// properties each client sets in its own :root, so one dialog wears each game's colors.
// The fallbacks are Zork's gold, so it still looks right if a client defines none.
// Tints are mixed from those properties rather than written as Zork's rgba, so Planetfall
// gets its own.
const PREFERENCES_STYLES = `
.prefs {
    --gold: var(--pref-accent, #c49a4c);
    --gold-bright: var(--pref-accent-bright, #e3c179);
    --ink: var(--pref-text-color, #ede4d3);
    --muted: var(--pref-text-muted, #bdb3a1);
    --dim: var(--pref-text-dim, #9c9384);
    --edge: var(--pref-border, rgba(196, 154, 76, 0.22));
    --raised: var(--pref-surface-raised, #221d16);
    --on-gold: #1a1206;
    --tint: color-mix(in srgb, var(--gold) 12%, transparent);
    --track-off: color-mix(in srgb, var(--dim) 40%, transparent);
    background: var(--pref-surface, #17140f);
    color: var(--ink);
    border: 1px solid var(--edge);
    border-radius: 14px;
    overflow: hidden;
    display: flex;
    flex-direction: column;
    min-height: 0;
    font-family: Roboto, system-ui, -apple-system, 'Segoe UI', Helvetica, Arial, sans-serif;
}

.prefs__bar {
    display: flex;
    align-items: baseline;
    justify-content: space-between;
    gap: 12px;
    padding: 20px 24px 0;
}
.prefs__title {
    font-family: Platypi, Georgia, serif;
    font-size: 1.45rem;
    font-weight: 500;
    letter-spacing: 0.02em;
    margin: 0;
}
.prefs__hint {
    font-size: 0.75rem;
    color: var(--dim);
}

/* Tabs: thirteen settings at once was the problem, so each tab holds a handful. */
.prefs__tabs {
    display: flex;
    gap: 4px;
    padding: 12px 24px 0;
    border-bottom: 1px solid var(--edge);
}
.prefs__tab {
    padding: 12px 16px 11px;
    margin-bottom: -1px;
    border: none;
    border-bottom: 2px solid transparent;
    background: none;
    color: var(--dim);
    font: inherit;
    font-size: 0.9rem;
    font-weight: 500;
    cursor: pointer;
    white-space: nowrap;
    transition: color 0.15s, border-color 0.15s;
}
.prefs__tab:hover {
    color: var(--ink);
}
.prefs__tab[aria-selected='true'] {
    color: var(--ink);
    border-bottom-color: var(--gold);
}
.prefs__tab:focus-visible {
    outline: 2px solid var(--gold-bright);
    outline-offset: -4px;
    border-radius: 6px;
}

/* The panels scroll, so the tabs and Done stay put on a short screen. All three share
   one grid cell, so the dialog takes the height of the tallest and keeps it. */
.prefs__panels {
    flex: 1 1 auto;
    min-height: 0;
    overflow-y: auto;
    display: grid;
}
.prefs__panel {
    grid-area: 1 / 1;
    min-width: 0;
    padding: 22px 24px;
}
.prefs__panel--inactive {
    visibility: hidden;
}
/* Where the dialog has to scroll anyway, a short tab should not scroll into the empty
   height of a tall one. */
@media (max-width: 599px), (max-height: 799px) {
    .prefs__panel--inactive {
        display: none;
    }
}

/* Every option is a real radio or checkbox behind a styled label, so checked state and
   keyboard behaviour come from the platform. */
.prefs input[type='radio'],
.prefs input[type='checkbox'] {
    position: absolute;
    width: 1px;
    height: 1px;
    margin: -1px;
    opacity: 0;
    pointer-events: none;
}
.prefs input:focus-visible + label {
    outline: 2px solid var(--gold-bright);
    outline-offset: 2px;
}
.prefs__sr {
    position: absolute;
    width: 1px;
    height: 1px;
    overflow: hidden;
    clip: rect(0 0 0 0);
    white-space: nowrap;
}

.prefs__intro {
    margin: 0 0 16px;
    font-size: 0.88rem;
    line-height: 1.5;
    color: var(--muted);
}

/* ---- Sound & pictures: the same big cards as the first-run question. */
.prefs__cards {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(240px, 1fr));
    gap: 14px;
}
.prefs__card {
    display: flex;
    flex-direction: column;
    gap: 12px;
    height: 100%;
    box-sizing: border-box;
    padding: 20px;
    border: 1px solid var(--edge);
    border-radius: 12px;
    background: var(--raised);
    cursor: pointer;
    user-select: none;
    transition: background-color 0.15s, border-color 0.15s;
}
.prefs__card:hover {
    border-color: var(--gold);
}
.prefs input:checked + .prefs__card {
    border-color: var(--gold);
    background: color-mix(in srgb, var(--gold) 10%, var(--raised));
}
.prefs__card-top {
    display: flex;
    align-items: center;
    justify-content: space-between;
}
.prefs__card-icon {
    display: grid;
    place-items: center;
    width: 52px;
    height: 52px;
    border-radius: 50%;
    background: var(--tint);
    border: 1px solid var(--edge);
    color: var(--gold-bright);
}
.prefs__card-icon svg {
    font-size: 28px;
}
.prefs__card-state {
    display: flex;
    align-items: center;
    gap: 8px;
    font-size: 0.75rem;
    color: var(--dim);
}
.prefs input:checked + .prefs__card .prefs__card-state {
    color: var(--gold-bright);
}
.prefs__card-title {
    font-family: Platypi, Georgia, serif;
    font-size: 1.2rem;
    font-weight: 600;
    color: var(--gold-bright);
}
.prefs__card-desc {
    font-size: 0.82rem;
    line-height: 1.5;
    color: var(--dim);
}

/* A switch, drawn inside the label that owns the checkbox. */
.prefs__switch {
    position: relative;
    flex: none;
    width: 44px;
    height: 26px;
    border-radius: 13px;
    background: var(--track-off);
    transition: background-color 0.15s;
}
.prefs__switch::after {
    content: '';
    position: absolute;
    top: 3px;
    left: 3px;
    width: 20px;
    height: 20px;
    border-radius: 50%;
    background: var(--ink);
    transition: transform 0.15s;
}
.prefs input:checked + label .prefs__switch {
    background: var(--gold);
}
.prefs input:checked + label .prefs__switch::after {
    transform: translateX(18px);
}

/* ---- Text: the specimen first, then the controls that change it. */
.prefs__specimen {
    min-height: 118px;
    box-sizing: border-box;
    margin-bottom: 22px;
    padding: 15px 17px;
    background: var(--pref-specimen-bg, #0c0a09);
    border: 1px solid var(--edge);
    border-radius: 10px;
}
.prefs__specimen p {
    margin: 0;
}
.prefs__specimen-echo {
    color: var(--gold);
    font-weight: 800;
    margin-bottom: 0.35em !important;
}
.prefs__specimen-marker {
    opacity: 0.5;
    font-weight: 400;
    margin-right: 0.6em;
}
.prefs__specimen-room {
    color: var(--gold-bright);
    letter-spacing: 0.14em;
    text-transform: uppercase;
    margin-bottom: 0.3em !important;
}
.prefs__specimen-body {
    opacity: 0.92;
}

.prefs__grid {
    display: grid;
    grid-template-columns: 128px minmax(0, 1fr);
    align-items: center;
    row-gap: 18px;
    column-gap: 16px;
}
.prefs__label {
    font-size: 0.84rem;
    color: var(--muted);
}
.prefs__inline {
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 14px;
}
.prefs__value {
    font-size: 0.84rem;
    color: var(--dim);
}

/* Typefaces as tiles: each one shows itself rather than describing itself. */
.prefs__tiles {
    display: grid;
    grid-template-columns: repeat(5, minmax(0, 1fr));
    gap: 8px;
}
.prefs__tile {
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 6px;
    height: 76px;
    padding: 0 4px;
    border: 1px solid var(--edge);
    border-radius: 10px;
    background: var(--raised);
    cursor: pointer;
    user-select: none;
    transition: background-color 0.15s, border-color 0.15s;
}
.prefs__tile:hover {
    border-color: var(--gold);
}
.prefs__tile-glyph {
    font-size: 1.5rem;
    line-height: 1;
}
.prefs__tile-name {
    font-size: 0.7rem;
    color: var(--dim);
    text-align: center;
}
.prefs input:checked + .prefs__tile {
    border-color: var(--gold);
    box-shadow: inset 0 0 0 1px var(--gold);
    background: color-mix(in srgb, var(--gold) 10%, var(--raised));
}
.prefs input:checked + .prefs__tile .prefs__tile-name {
    color: var(--gold-bright);
}

/* Segmented control: one row of options in a shared well. */
.prefs__seg {
    display: flex;
    flex-wrap: wrap;
    gap: 3px;
    width: fit-content;
    padding: 3px;
    background: var(--raised);
    border: 1px solid var(--edge);
    border-radius: 9px;
}
.prefs__seg label {
    display: flex;
    align-items: center;
    min-height: 34px;
    box-sizing: border-box;
    padding: 0 14px;
    border-radius: 6px;
    font-size: 0.82rem;
    color: var(--muted);
    cursor: pointer;
    white-space: nowrap;
    user-select: none;
    transition: background-color 0.15s, color 0.15s;
}
.prefs__seg label:hover {
    color: var(--ink);
    background: var(--tint);
}
.prefs__seg input:checked + label {
    background: var(--gold);
    color: var(--on-gold);
    font-weight: 600;
}
.prefs__seg input:disabled + label {
    opacity: 0.35;
    cursor: not-allowed;
}
.prefs__seg input:disabled + label:hover {
    background: none;
    color: var(--muted);
}

/* Sizes as a ladder of letters, sitting on one baseline, so bigger looks bigger. */
.prefs__seg--ladder label {
    justify-content: center;
    align-items: flex-end;
    width: 44px;
    height: 38px;
    padding: 0 0 6px;
    font-family: Platypi, Georgia, serif;
    font-weight: 500;
    line-height: 1;
}
.prefs__seg--ladder input:checked + label {
    font-weight: 600;
}

/* ---- Screen: a switch per thing on screen, each saying what it is. */
.prefs__section {
    margin: 22px 0 4px;
    font-size: 0.7rem;
    font-weight: 500;
    letter-spacing: 0.14em;
    text-transform: uppercase;
    color: var(--gold);
}
.prefs__section:first-child {
    margin-top: 0;
}
.prefs__row label {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 16px;
    min-height: 54px;
    cursor: pointer;
    user-select: none;
}
/* Rules only between neighbours, so the compass switch stays joined to its size. */
.prefs__row + .prefs__row label {
    border-top: 1px solid color-mix(in srgb, var(--gold) 12%, transparent);
}
.prefs__row-text {
    display: flex;
    flex-direction: column;
    gap: 2px;
}
.prefs__row-name {
    font-size: 0.9rem;
    font-weight: 500;
}
.prefs__row-desc {
    font-size: 0.78rem;
    color: var(--dim);
}
.prefs__row label:hover .prefs__switch {
    box-shadow: 0 0 0 1px var(--gold);
}
.prefs__subrow {
    display: flex;
    align-items: center;
    justify-content: space-between;
    flex-wrap: wrap;
    gap: 10px 16px;
    padding: 2px 0 10px;
    transition: opacity 0.15s;
}
.prefs__subrow--off {
    opacity: 0.45;
}

.prefs__foot {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 12px;
    padding: 14px 24px;
    border-top: 1px solid var(--edge);
}
.prefs__done {
    font: inherit;
    font-size: 0.88rem;
    font-weight: 700;
    letter-spacing: 0.01em;
    min-height: 44px;
    padding: 0 30px;
    border-radius: 999px;
    border: 1px solid var(--gold);
    background: var(--gold);
    color: var(--on-gold);
    cursor: pointer;
    transition: background-color 0.15s, box-shadow 0.15s;
}
.prefs__done:hover {
    background: var(--gold-bright);
    box-shadow: 0 0 16px color-mix(in srgb, var(--gold) 35%, transparent);
}
.prefs__done:focus-visible {
    outline: 2px solid var(--gold-bright);
    outline-offset: 3px;
}

@media (max-width: 560px) {
    .prefs__bar,
    .prefs__panel,
    .prefs__foot {
        padding-left: 16px;
        padding-right: 16px;
    }
    .prefs__bar {
        flex-direction: column;
        gap: 2px;
    }
    .prefs__tabs {
        padding: 8px 8px 0;
        gap: 0;
    }
    .prefs__tab {
        padding: 12px 10px 11px;
    }
    .prefs__grid {
        grid-template-columns: minmax(0, 1fr);
        row-gap: 8px;
    }
    .prefs__grid > .prefs__label:not(:first-child) {
        margin-top: 12px;
    }
    .prefs__tiles {
        grid-template-columns: repeat(3, minmax(0, 1fr));
    }
}
`;

interface PreferencesModalProps {
    open: boolean;
    handleClose: () => void;
    /** The game's own base transcript size, so the specimen renders at true scale. */
    baseFontSizePx: number;
    /**
     * Whether this game has artwork for any of its rooms. Off by default: a toggle for
     * pictures that do not exist would be a control that does nothing.
     */
    hasLocationImages?: boolean;
    /**
     * Whether this game has a narrator voice to read responses aloud. Off by default for the
     * same reason as `hasLocationImages`: a voice toggle in a silent game would do nothing.
     */
    hasNarratorVoice?: boolean;
    /** A few lines of this game's own prose for the specimen to render. */
    specimenCommand?: string;
    specimenRoom?: string;
    specimenBody?: string;
}

type TabId = 'media' | 'text' | 'screen';

// data-* props land on a control's outer element in MUI; here they go straight on the
// input, so checked and disabled state are observable.
const testId = (id: string) => ({'data-testid': id}) as React.InputHTMLAttributes<HTMLInputElement>;

interface SegmentedProps<T extends string> {
    name: string;
    value: T;
    options: readonly T[];
    labels: Record<T, string>;
    onChange: (value: string) => void;
    disabled?: boolean;
    testIdPrefix: string;
    labelledBy: string;
}

function Segmented<T extends string>({
    name,
    value,
    options,
    labels,
    onChange,
    disabled,
    testIdPrefix,
    labelledBy,
}: SegmentedProps<T>) {
    return (
        <div className="prefs__seg" role="radiogroup" aria-labelledby={labelledBy}>
            {options.map((option) => (
                <React.Fragment key={option}>
                    <input
                        type="radio"
                        id={`${name}-${option}`}
                        name={name}
                        value={option}
                        checked={value === option}
                        disabled={disabled}
                        onChange={(event) => onChange(event.target.value)}
                        {...testId(`${testIdPrefix}-${option}`)}
                    />
                    <label htmlFor={`${name}-${option}`}>{labels[option]}</label>
                </React.Fragment>
            ))}
        </div>
    );
}

interface SwitchProps {
    id: string;
    name: string;
    description: string;
    checked: boolean;
    onChange: (checked: boolean) => void;
    testIdName: string;
}

/** A row on the Screen tab: what the thing is, what it does, and its switch. */
const SwitchRow: React.FC<SwitchProps> = ({
    id,
    name,
    description,
    checked,
    onChange,
    testIdName,
}) => (
    <div className="prefs__row">
        <input
            type="checkbox"
            role="switch"
            id={id}
            checked={checked}
            onChange={(event) => onChange(event.target.checked)}
            aria-labelledby={`${id}-name`}
            aria-describedby={`${id}-desc`}
            {...testId(testIdName)}
        />
        <label htmlFor={id}>
            <span className="prefs__row-text">
                <span className="prefs__row-name" id={`${id}-name`}>
                    {name}
                </span>
                <span className="prefs__row-desc" id={`${id}-desc`}>
                    {description}
                </span>
            </span>
            <span className="prefs__switch" aria-hidden="true" />
        </label>
    </div>
);

/**
 * A card on the Sound & pictures tab. Named and worded as on the first-run question,
 * because this is where a player who answered it comes to change their mind.
 */
const MediaCard: React.FC<SwitchProps & {icon: React.ReactNode}> = ({
    id,
    name,
    description,
    checked,
    onChange,
    testIdName,
    icon,
}) => (
    <div>
        <input
            type="checkbox"
            role="switch"
            id={id}
            checked={checked}
            onChange={(event) => onChange(event.target.checked)}
            aria-labelledby={`${id}-name`}
            aria-describedby={`${id}-desc`}
            {...testId(testIdName)}
        />
        <label htmlFor={id} className="prefs__card">
            <span className="prefs__card-top">
                <span className="prefs__card-icon" aria-hidden="true">
                    {icon}
                </span>
                <span className="prefs__card-state" aria-hidden="true">
                    {checked ? 'On' : 'Off'}
                    <span className="prefs__switch" />
                </span>
            </span>
            <span className="prefs__card-title" id={`${id}-name`}>
                {name}
            </span>
            <span className="prefs__card-desc" id={`${id}-desc`}>
                {description}
            </span>
        </label>
    </div>
);

/** The label in the ladder is a letter, sized by the same scale as the transcript. */
const LADDER_GLYPH_PX = 18;

type ContentProps = Omit<PreferencesModalProps, 'open'> &
    Required<Pick<PreferencesModalProps, 'specimenCommand' | 'specimenRoom' | 'specimenBody'>>;

// Rendered inside the Dialog, which unmounts it on close: every opening starts on the
// first tab, which is where the first-run question says to come to change your answer.
const PreferencesContent: React.FC<ContentProps> = ({
    handleClose,
    baseFontSizePx,
    hasLocationImages = false,
    hasNarratorVoice = false,
    specimenCommand,
    specimenRoom,
    specimenBody,
}) => {
    const {
        transcriptFontSize,
        setTranscriptFontSize,
        transcriptFont,
        setTranscriptFont,
        transcriptLineSpacing,
        setTranscriptLineSpacing,
        transcriptMarker,
        setTranscriptMarker,
        showCompass,
        setShowCompass,
        compassSize,
        setCompassSize,
        showVerbsMenu,
        setShowVerbsMenu,
        showCommandsMenu,
        setShowCommandsMenu,
        showLocationButton,
        setShowLocationButton,
        showInventoryButton,
        setShowInventoryButton,
        showLocationImages,
        setShowLocationImages,
        animations,
        setAnimations,
        narratorVoice,
        setNarratorVoice,
    } = useGameContext();

    // A game with neither a voice nor artwork has nothing for that tab to hold, so it has
    // no such tab; a game with one of them names the tab for what it has.
    const mediaLabel =
        hasNarratorVoice && hasLocationImages
            ? 'Sound & pictures'
            : hasNarratorVoice
              ? 'Sound'
              : 'Pictures';
    const tabs: {id: TabId; label: string}[] = [
        ...(hasNarratorVoice || hasLocationImages
            ? [{id: 'media' as TabId, label: mediaLabel}]
            : []),
        {id: 'text', label: 'Text'},
        {id: 'screen', label: 'Screen'},
    ];
    const [tab, setTab] = useState<TabId>(tabs[0].id);

    // Arrow keys move between tabs, as the ARIA tabs pattern expects: only the selected
    // tab is in the Tab order.
    const onTabKeyDown = (event: React.KeyboardEvent) => {
        const current = tabs.findIndex((t) => t.id === tab);
        const last = tabs.length - 1;
        const next =
            event.key === 'ArrowRight'
                ? current === last
                    ? 0
                    : current + 1
                : event.key === 'ArrowLeft'
                  ? current === 0
                      ? last
                      : current - 1
                  : event.key === 'Home'
                    ? 0
                    : event.key === 'End'
                      ? last
                      : -1;
        if (next < 0) return;
        event.preventDefault();
        setTab(tabs[next].id);
        document.getElementById(`prefs-tab-${tabs[next].id}`)?.focus();
    };

    // Every control applies immediately. The specimen is the preview, so a Save button
    // would only put a step between making a choice and seeing it.
    const specimenStyle: React.CSSProperties = {
        fontFamily: TRANSCRIPT_FONT_STACKS[transcriptFont],
        fontSize: `${transcriptFontSizePx(baseFontSizePx, transcriptFontSize)}px`,
        lineHeight: transcriptLineHeight(transcriptLineSpacing),
    };

    // A fixed command number keeps the specimen steady while you compare options.
    const marker = formatTranscriptMarker(transcriptMarker, 12);

    // All three render, stacked in one grid cell, so the dialog is always as tall as
    // its tallest tab and switching tabs never moves the tab you just clicked.
    const panels: Record<TabId, React.ReactNode> = {
        media: (
            <>
                {hasNarratorVoice && hasLocationImages && (
                    <p className="prefs__intro">
                        How the story reaches you. Turn on either, both, or neither.
                    </p>
                )}
                <div className="prefs__cards">
                    {hasNarratorVoice && (
                        <MediaCard
                            id="pref-narrator-voice"
                            name="Narration"
                            description="A narrator reads every response aloud. Turn your sound on."
                            checked={narratorVoice}
                            onChange={setNarratorVoice}
                            testIdName="toggle-narrator-voice"
                            icon={<RecordVoiceOverIcon fontSize="inherit" />}
                        />
                    )}
                    {hasLocationImages && (
                        <MediaCard
                            id="pref-location-images"
                            name="Background images"
                            description="Artwork of each room fades in behind the text the first time you arrive."
                            checked={showLocationImages}
                            onChange={setShowLocationImages}
                            testIdName="toggle-location-images"
                            icon={<LandscapeIcon fontSize="inherit" />}
                        />
                    )}
                </div>
            </>
        ),
        text: (
            <>
                <div className="prefs__specimen" style={specimenStyle} aria-hidden="true">
                    <p className="prefs__specimen-echo">
                        {marker && <span className="prefs__specimen-marker">{marker}</span>}
                        &gt; {specimenCommand}
                    </p>
                    <p className="prefs__specimen-room">{specimenRoom}</p>
                    <p className="prefs__specimen-body">{specimenBody}</p>
                </div>

                <div className="prefs__grid">
                    <span className="prefs__label" id="prefs-typeface-label">
                        Typeface
                    </span>
                    <div
                        className="prefs__tiles"
                        role="radiogroup"
                        aria-labelledby="prefs-typeface-label"
                    >
                        {TRANSCRIPT_FONTS.map((font) => (
                            <React.Fragment key={font}>
                                <input
                                    type="radio"
                                    id={`transcript-font-${font}`}
                                    name="transcript-font"
                                    value={font}
                                    checked={transcriptFont === font}
                                    onChange={(event) =>
                                        isTranscriptFont(event.target.value) &&
                                        setTranscriptFont(event.target.value)
                                    }
                                    {...testId(`font-${font}`)}
                                />
                                <label htmlFor={`transcript-font-${font}`} className="prefs__tile">
                                    {/* Set in its own face: the fastest way to judge one. */}
                                    <span
                                        className="prefs__tile-glyph"
                                        style={{fontFamily: TRANSCRIPT_FONT_STACKS[font]}}
                                        aria-hidden="true"
                                    >
                                        Aa
                                    </span>
                                    <span className="prefs__tile-name">
                                        {TRANSCRIPT_FONT_LABELS[font]}
                                    </span>
                                </label>
                            </React.Fragment>
                        ))}
                    </div>

                    <span className="prefs__label" id="prefs-size-label">
                        Size
                    </span>
                    <div className="prefs__inline">
                        <div
                            className="prefs__seg prefs__seg--ladder"
                            role="radiogroup"
                            aria-labelledby="prefs-size-label"
                        >
                            {TRANSCRIPT_FONT_SIZES.map((size) => (
                                <React.Fragment key={size}>
                                    <input
                                        type="radio"
                                        id={`transcript-font-size-${size}`}
                                        name="transcript-font-size"
                                        value={size}
                                        checked={transcriptFontSize === size}
                                        onChange={(event) =>
                                            isTranscriptFontSize(event.target.value) &&
                                            setTranscriptFontSize(event.target.value)
                                        }
                                        {...testId(`font-size-${size}`)}
                                    />
                                    <label
                                        htmlFor={`transcript-font-size-${size}`}
                                        title={TRANSCRIPT_FONT_SIZE_LABELS[size]}
                                        style={{
                                            fontSize: `${Math.round(LADDER_GLYPH_PX * TRANSCRIPT_FONT_SCALE[size])}px`,
                                        }}
                                    >
                                        <span aria-hidden="true">A</span>
                                        <span className="prefs__sr">
                                            {TRANSCRIPT_FONT_SIZE_LABELS[size]}
                                        </span>
                                    </label>
                                </React.Fragment>
                            ))}
                        </div>
                        <span className="prefs__value" aria-hidden="true">
                            {TRANSCRIPT_FONT_SIZE_LABELS[transcriptFontSize]}
                        </span>
                    </div>

                    <span className="prefs__label" id="prefs-spacing-label">
                        Line spacing
                    </span>
                    <Segmented
                        name="line-spacing"
                        value={transcriptLineSpacing}
                        options={TRANSCRIPT_LINE_SPACINGS}
                        labels={TRANSCRIPT_LINE_SPACING_LABELS}
                        onChange={(value) =>
                            isTranscriptLineSpacing(value) && setTranscriptLineSpacing(value)
                        }
                        testIdPrefix="line-spacing"
                        labelledBy="prefs-spacing-label"
                    />

                    <span className="prefs__label" id="prefs-marker-label">
                        Before commands
                    </span>
                    <Segmented
                        name="transcript-marker"
                        value={transcriptMarker}
                        options={TRANSCRIPT_MARKERS}
                        labels={TRANSCRIPT_MARKER_LABELS}
                        onChange={(value) =>
                            isTranscriptMarker(value) && setTranscriptMarker(value)
                        }
                        testIdPrefix="marker"
                        labelledBy="prefs-marker-label"
                    />
                </div>
            </>
        ),
        screen: (
            <>
                {/* In the order they sit under the command line. */}
                <h3 className="prefs__section">Buttons under the command line</h3>
                <SwitchRow
                    id="pref-verbs"
                    name="Verbs"
                    description="Pick a verb to start a command."
                    checked={showVerbsMenu}
                    onChange={setShowVerbsMenu}
                    testIdName="toggle-verbs-menu"
                />
                <SwitchRow
                    id="pref-inventory"
                    name="Inventory"
                    description="What you are carrying, and what you can do with it."
                    checked={showInventoryButton}
                    onChange={setShowInventoryButton}
                    testIdName="toggle-inventory-button"
                />
                <SwitchRow
                    id="pref-location"
                    name="Location"
                    description="What is in the room, and what you can do with it."
                    checked={showLocationButton}
                    onChange={setShowLocationButton}
                    testIdName="toggle-location-button"
                />
                <SwitchRow
                    id="pref-commands"
                    name="Commands"
                    description="Common commands like look and wait, in one click."
                    checked={showCommandsMenu}
                    onChange={setShowCommandsMenu}
                    testIdName="toggle-commands-menu"
                />

                <h3 className="prefs__section">Compass</h3>
                <SwitchRow
                    id="pref-compass"
                    name="Show the compass"
                    description="Click a direction to go that way."
                    checked={showCompass}
                    onChange={setShowCompass}
                    testIdName="toggle-compass"
                />
                <div className={`prefs__subrow${showCompass ? '' : ' prefs__subrow--off'}`}>
                    <span className="prefs__label" id="prefs-compass-size-label">
                        Size
                    </span>
                    <Segmented
                        name="compass-size"
                        value={compassSize}
                        options={COMPASS_SIZES}
                        labels={COMPASS_SIZE_LABELS}
                        onChange={(value) => isCompassSize(value) && setCompassSize(value)}
                        // Sizing a hidden compass does nothing, so this is disabled
                        // rather than silently inert.
                        disabled={!showCompass}
                        testIdPrefix="compass-size"
                        labelledBy="prefs-compass-size-label"
                    />
                </div>

                <h3 className="prefs__section">Motion</h3>
                <SwitchRow
                    id="pref-animations"
                    name="Animations"
                    description="Fades, pulses and other movement on screen."
                    checked={animations}
                    onChange={setAnimations}
                    testIdName="toggle-animations"
                />
            </>
        ),
    };

    return (
        <div className="prefs">
            <div className="prefs__bar">
                <h2 className="prefs__title" id="preferences-dialog-title">
                    Preferences
                </h2>
                <span className="prefs__hint">Changes apply as you make them</span>
            </div>

            <div className="prefs__tabs" role="tablist" aria-label="Preference sections">
                {tabs.map(({id, label}) => (
                    <button
                        key={id}
                        type="button"
                        role="tab"
                        id={`prefs-tab-${id}`}
                        className="prefs__tab"
                        aria-selected={tab === id}
                        aria-controls={`prefs-panel-${id}`}
                        tabIndex={tab === id ? 0 : -1}
                        onClick={() => setTab(id)}
                        onKeyDown={onTabKeyDown}
                        data-testid={`preferences-tab-${id}`}
                    >
                        {label}
                    </button>
                ))}
            </div>

            <div className="prefs__panels">
                {tabs.map(({id}) => (
                    <div
                        key={id}
                        role="tabpanel"
                        id={`prefs-panel-${id}`}
                        aria-labelledby={`prefs-tab-${id}`}
                        aria-hidden={tab !== id}
                        className={`prefs__panel${tab === id ? '' : ' prefs__panel--inactive'}`}
                        data-testid={`preferences-panel-${id}`}
                    >
                        {panels[id]}
                    </div>
                ))}
            </div>

            <div className="prefs__foot">
                <span className="prefs__hint">Saved on this device</span>
                <button
                    type="button"
                    className="prefs__done"
                    onClick={handleClose}
                    data-testid="preferences-done"
                >
                    Done
                </button>
            </div>
        </div>
    );
};

const PreferencesModal: React.FC<PreferencesModalProps> = ({
    open,
    handleClose,
    specimenCommand = 'open the mailbox',
    specimenRoom = 'West of House',
    specimenBody = 'Opening the small mailbox reveals a leaflet.',
    ...rest
}) => (
    <Dialog
        data-testid="preferences-dialog"
        open={open}
        fullWidth
        maxWidth="sm"
        onClose={handleClose}
        aria-labelledby="preferences-dialog-title"
        PaperProps={{
            sx: {
                backgroundColor: 'transparent',
                backgroundImage: 'none',
                boxShadow: '0 24px 60px rgba(0, 0, 0, 0.6)',
                borderRadius: '14px',
                // Wide enough for the five typeface tiles beside their label.
                maxWidth: '700px',
                m: {xs: 2, sm: 4},
                width: {xs: 'calc(100% - 32px)', sm: 'calc(100% - 64px)'},
                maxHeight: {xs: 'calc(100% - 32px)', sm: 'calc(100% - 64px)'},
            },
        }}
    >
        <style>{PREFERENCES_STYLES}</style>
        <PreferencesContent
            handleClose={handleClose}
            specimenCommand={specimenCommand}
            specimenRoom={specimenRoom}
            specimenBody={specimenBody}
            {...rest}
        />
    </Dialog>
);

export default PreferencesModal;
