import React from 'react';
import {act, render, screen, fireEvent} from '@testing-library/react';
import {
    Compass,
    compassScale,
    fitCompassScale,
    MIN_COMPASS_FIT_SCALE,
    useCompassFit,
} from '@zork-ai/shared-types';

describe('Compass Component', () => {
    // Helper function to find a polygon by its ID (scoped to the rose svg, since
    // the up/down controls render their own MUI icon <svg> elements too)
    const findPolygonById = (id: string) => {
        const svg = document.querySelector('[data-testid="compass-rose"]');
        return svg?.querySelector(`#${id}`);
    };

    test('renders compass with all directions', () => {
        render(<Compass />);

        // Check that all direction polygons exist
        expect(findPolygonById('North')).toBeInTheDocument();
        expect(findPolygonById('South')).toBeInTheDocument();
        expect(findPolygonById('East')).toBeInTheDocument();
        expect(findPolygonById('West')).toBeInTheDocument();
        expect(findPolygonById('NorthEast')).toBeInTheDocument();
        expect(findPolygonById('NorthWest')).toBeInTheDocument();
        expect(findPolygonById('SouthEast')).toBeInTheDocument();
        expect(findPolygonById('SouthWest')).toBeInTheDocument();
    });

    test('renders a framing ring and cardinal labels', () => {
        render(<Compass />);

        const svg = document.querySelector('[data-testid="compass-rose"]');
        expect(svg?.querySelector('.compass-ring')).toBeInTheDocument();

        const labels = Array.from(svg?.querySelectorAll('.compass-label') ?? []).map(
            (el) => el.textContent,
        );
        expect(labels).toEqual(expect.arrayContaining(['N', 'E', 'S', 'W']));
    });

    test('highlights available exits', () => {
        // Map direction indices to Direction enum values
        const exits = ['0', '2']; // North and East

        render(<Compass exits={exits} />);

        // Check that North and East are highlighted as available
        expect(findPolygonById('North')?.classList.contains('available')).toBe(true);
        expect(findPolygonById('East')?.classList.contains('available')).toBe(true);

        // Check that other directions are not highlighted
        expect(findPolygonById('South')?.classList.contains('available')).toBe(false);
        expect(findPolygonById('West')?.classList.contains('available')).toBe(false);
    });

    test('calls onCompassClick with correct direction when clicked', () => {
        const mockOnCompassClick = jest.fn();

        render(<Compass onCompassClick={mockOnCompassClick} />);

        const svg = document.querySelector('[data-testid="compass-rose"]');
        if (!svg) throw new Error('SVG not found');

        // Mock getBoundingClientRect to return a fixed size
        // This allows us to simulate clicks at specific positions
        const mockRect = {
            width: 100,
            height: 100,
            left: 0,
            top: 0,
            right: 100,
            bottom: 100,
            x: 0,
            y: 0,
            toJSON: () => {},
        };

        svg.getBoundingClientRect = jest.fn().mockReturnValue(mockRect);

        // Simulate click on North (top center)
        fireEvent.click(svg, {
            clientX: 50, // Center X
            clientY: 10, // Near top
        });
        expect(mockOnCompassClick).toHaveBeenLastCalledWith('North');

        // Simulate click on East (right center)
        fireEvent.click(svg, {
            clientX: 90, // Near right
            clientY: 50, // Center Y
        });
        expect(mockOnCompassClick).toHaveBeenLastCalledWith('East');

        // Simulate click on South (bottom center)
        fireEvent.click(svg, {
            clientX: 50, // Center X
            clientY: 90, // Near bottom
        });
        expect(mockOnCompassClick).toHaveBeenLastCalledWith('South');

        // Simulate click on West (left center)
        fireEvent.click(svg, {
            clientX: 10, // Near left
            clientY: 50, // Center Y
        });
        expect(mockOnCompassClick).toHaveBeenLastCalledWith('West');
    });

    test('does not call onCompassClick when not provided', () => {
        render(<Compass />);

        const svg = document.querySelector('[data-testid="compass-rose"]');
        if (!svg) throw new Error('SVG not found');

        // Mock getBoundingClientRect
        const mockRect = {
            width: 100,
            height: 100,
            left: 0,
            top: 0,
            right: 100,
            bottom: 100,
            x: 0,
            y: 0,
            toJSON: () => {},
        };

        svg.getBoundingClientRect = jest.fn().mockReturnValue(mockRect);

        // This should not throw an error
        fireEvent.click(svg, {
            clientX: 50,
            clientY: 10,
        });
    });

    test('applies additional className and props', () => {
        const testClass = 'test-class';
        const testId = 'test-compass';

        render(<Compass className={testClass} data-testid={testId} />);

        const svg = screen.getByTestId(testId);
        expect(svg).toHaveClass(testClass);
    });

    describe('up/down lift controls', () => {
        // Index 10 = Up, 11 = Down in the Direction map. Both controls always render;
        // they are enabled only when that exit is available (disabled + dimmed otherwise).
        test('enables the up control only when Up is an available exit', () => {
            render(<Compass exits={['10']} />);
            expect(screen.getByTestId('compass-up')).toBeEnabled();
            expect(screen.getByTestId('compass-down')).toBeDisabled();
        });

        test('enables the down control when Down is an available exit', () => {
            render(<Compass exits={['11']} />);
            expect(screen.getByTestId('compass-down')).toBeEnabled();
            expect(screen.getByTestId('compass-up')).toBeDisabled();
        });

        test('disables both controls when neither is an exit', () => {
            render(<Compass exits={['0', '2']} />);
            expect(screen.getByTestId('compass-up')).toBeDisabled();
            expect(screen.getByTestId('compass-down')).toBeDisabled();
        });

        test('clicking the up control calls onCompassClick with "up"', () => {
            const mockOnCompassClick = jest.fn();
            render(<Compass exits={['10']} onCompassClick={mockOnCompassClick} />);
            fireEvent.click(screen.getByTestId('compass-up'));
            expect(mockOnCompassClick).toHaveBeenCalledWith('up');
        });

        test('clicking the down control calls onCompassClick with "down"', () => {
            const mockOnCompassClick = jest.fn();
            render(<Compass exits={['11']} onCompassClick={mockOnCompassClick} />);
            fireEvent.click(screen.getByTestId('compass-down'));
            expect(mockOnCompassClick).toHaveBeenCalledWith('down');
        });
    });

    test('forwards its ref to the outer box, so a client can measure it', () => {
        const ref = React.createRef<HTMLDivElement>();
        render(<Compass ref={ref} data-testid="outer" />);
        expect(ref.current).toBe(screen.getByTestId('outer'));
    });

    // A short desktop window makes the transcript shorter than the compass that floats over
    // it, which then hung out of the transcript and over the command line. The fit keeps it
    // inside. The numbers below are a real layout: a 1280px-wide window, transcript from
    // y=152, compass box 234px tall with its top at y=176 (a 24px inset).
    describe('fitting a short transcript', () => {
        const layout = {naturalHeight: 234, panelTop: 152, compassTop: 176};

        describe('fitCompassScale', () => {
            test("keeps the player's size when the transcript has room for it", () => {
                expect(fitCompassScale({...layout, preferredScale: 1, panelBottom: 647})).toBe(1);
                expect(fitCompassScale({...layout, preferredScale: 1.18, panelBottom: 647})).toBe(
                    1.18,
                );
            });

            test('shrinks it to leave the same gap below as above when the transcript is short', () => {
                // 1280x600: the transcript ends at y=381, so the compass gets 381 - 24 - 176.
                const scale = fitCompassScale({...layout, preferredScale: 1, panelBottom: 381});
                expect(scale).toBeCloseTo(181 / 234);
                expect(layout.compassTop + 234 * scale!).toBeLessThanOrEqual(381 - 24);
            });

            test('never draws it larger than the size the player chose', () => {
                expect(fitCompassScale({...layout, preferredScale: 0.7, panelBottom: 381})).toBe(
                    0.7,
                );
            });

            test('hides it when even the smallest size would not fit', () => {
                // 1280x540: the transcript ends at y=321, leaving room for about half a compass.
                expect(
                    fitCompassScale({...layout, preferredScale: 1, panelBottom: 321}),
                ).toBeNull();
            });

            test('leaves the size alone when nothing is laid out to measure', () => {
                // jsdom, or the compass is display:none on a phone.
                expect(
                    fitCompassScale({
                        preferredScale: 1,
                        naturalHeight: 0,
                        panelTop: 0,
                        panelBottom: 0,
                        compassTop: 0,
                    }),
                ).toBe(1);
            });

            test('never shrinks it below the smallest size a player can pick', () => {
                expect(MIN_COMPASS_FIT_SCALE).toBe(compassScale('xsmall'));
            });
        });

        describe('useCompassFit', () => {
            // jsdom does no layout, so the boxes are stubbed and ResizeObserver is driven by hand.
            let panelBottom: number;
            let resize: () => void;
            const originalResizeObserver = globalThis.ResizeObserver;

            function Harness({preferredScale}: {preferredScale: number}) {
                const panel = React.useRef<HTMLDivElement>(null);
                const fit = useCompassFit(panel, preferredScale);
                return (
                    <div ref={panel} data-testid="panel">
                        <Compass
                            ref={fit.compassRef}
                            data-testid="fitted-compass"
                            style={{
                                transform: `scale(${fit.scale})`,
                                visibility: fit.hidden ? 'hidden' : undefined,
                            }}
                        />
                    </div>
                );
            }

            beforeEach(() => {
                panelBottom = 381;
                jest.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(
                    function (this: HTMLElement) {
                        const top =
                            this.dataset.testid === 'panel' ? layout.panelTop : layout.compassTop;
                        const bottom = this.dataset.testid === 'panel' ? panelBottom : 0;
                        return {top, bottom} as DOMRect;
                    },
                );
                jest.spyOn(HTMLElement.prototype, 'offsetHeight', 'get').mockImplementation(
                    function (this: HTMLElement) {
                        return this.dataset.testid === 'fitted-compass' ? layout.naturalHeight : 0;
                    },
                );
                globalThis.ResizeObserver = class {
                    constructor(callback: () => void) {
                        resize = callback;
                    }
                    observe() {}
                    unobserve() {}
                    disconnect() {}
                } as unknown as typeof ResizeObserver;
            });

            afterEach(() => {
                jest.restoreAllMocks();
                globalThis.ResizeObserver = originalResizeObserver;
            });

            test('draws the compass at the fitted size before it is ever seen', () => {
                render(<Harness preferredScale={1} />);
                const compass = screen.getByTestId('fitted-compass');
                expect(compass.style.transform).toBe(`scale(${181 / 234})`);
                expect(compass.style.visibility).toBe('');
            });

            test('hides it when the transcript shrinks, and brings it back when it grows', () => {
                render(<Harness preferredScale={1} />);
                const compass = screen.getByTestId('fitted-compass');

                panelBottom = 321;
                act(() => resize());
                expect(compass.style.visibility).toBe('hidden');

                panelBottom = 647;
                act(() => resize());
                expect(compass.style.visibility).toBe('');
                expect(compass.style.transform).toBe('scale(1)');
            });

            test('refits when the player picks another size', () => {
                const {rerender} = render(<Harness preferredScale={1} />);
                rerender(<Harness preferredScale={0.7} />);
                expect(screen.getByTestId('fitted-compass').style.transform).toBe('scale(0.7)');
            });
        });
    });
});
