import {renderHook} from '@testing-library/react';
import {useNarratorVoice} from '@zork-ai/shared-types';

describe('useNarratorVoice', () => {
    const narrator = {speak: jest.fn().mockResolvedValue(undefined), stop: jest.fn()};
    const createNarrator = jest.fn(() => narrator);

    beforeEach(() => jest.clearAllMocks());

    const render = (enabled: boolean) =>
        renderHook(({on}) => useNarratorVoice('https://api/Game', on, createNarrator), {
            initialProps: {on: enabled},
        });

    test('makes one narrator for the game, at its base url', () => {
        const {rerender} = render(true);
        rerender({on: true});

        expect(createNarrator).toHaveBeenCalledTimes(1);
        expect(createNarrator).toHaveBeenCalledWith('https://api/Game');
    });

    test('keeps quiet when the voice is off', () => {
        const {result} = render(false);

        result.current('You go north.', 'Hall');

        expect(narrator.speak).not.toHaveBeenCalled();
    });

    test('speaks a response without its room-name line', () => {
        const {result} = render(true);

        result.current('Hall (North)\nA brass lamp is here.', 'Hall (North)');

        expect(narrator.speak).toHaveBeenCalledWith('A brass lamp is here.');
    });

    test('speaks only the room description when the game opens', () => {
        const {result} = render(true);

        result.current(
            'ZORK AI One\nRevision 76\n\nHall (North)\nA brass lamp is here.',
            'Hall (North)',
            {
                opening: true,
            },
        );

        expect(narrator.speak).toHaveBeenCalledWith('A brass lamp is here.');
    });

    test('a handler captured before switching off stays quiet afterwards', () => {
        const {result, rerender} = render(true);
        const captured = result.current;

        rerender({on: false});
        captured('You go north.', 'Hall');

        expect(narrator.speak).not.toHaveBeenCalled();
    });

    test('switching the voice off silences the line in progress', () => {
        const {rerender} = render(true);
        narrator.stop.mockClear();

        rerender({on: false});

        expect(narrator.stop).toHaveBeenCalled();
    });

    test('leaving the game silences it', () => {
        const {unmount} = render(true);
        narrator.stop.mockClear();

        unmount();

        expect(narrator.stop).toHaveBeenCalled();
    });
});
