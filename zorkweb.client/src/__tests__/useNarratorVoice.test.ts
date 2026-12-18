import {fireEvent, renderHook} from '@testing-library/react';
import {useNarratorVoice} from '@zork-ai/shared-types';

describe('useNarratorVoice', () => {
    const narrator = {
        speak: jest.fn().mockResolvedValue(undefined),
        stop: jest.fn(),
        unlock: jest.fn(),
    };
    const createNarrator = jest.fn(() => narrator);

    beforeEach(() => jest.clearAllMocks());

    const render = (enabled: boolean) =>
        renderHook(({on}) => useNarratorVoice('https://api/Game', on, createNarrator), {
            initialProps: {on: enabled},
        });

    const data = {
        response: 'Hall (North)\nA brass lamp is here.',
        locationName: 'Hall (North)',
        narrationToken: 'tok',
    };

    test('makes one narrator for the game, at its base url', () => {
        const {rerender} = render(true);
        rerender({on: true});

        expect(createNarrator).toHaveBeenCalledTimes(1);
        expect(createNarrator).toHaveBeenCalledWith('https://api/Game');
    });

    test('keeps quiet when the voice is off', () => {
        const {result} = render(false);

        result.current(data);

        expect(narrator.speak).not.toHaveBeenCalled();
    });

    test('hands the server the raw response, its room and its token', () => {
        const {result} = render(true);

        result.current(data);

        expect(narrator.speak).toHaveBeenCalledWith({
            response: 'Hall (North)\nA brass lamp is here.',
            locationName: 'Hall (North)',
            token: 'tok',
            opening: false,
        });
    });

    test('marks the opening of a game as an opening', () => {
        const {result} = render(true);

        result.current(data, {opening: true});

        expect(narrator.speak).toHaveBeenCalledWith(expect.objectContaining({opening: true}));
    });

    test('a handler captured before switching off stays quiet afterwards', () => {
        const {result, rerender} = render(true);
        const captured = result.current;

        rerender({on: false});
        captured(data);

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

    test('a keypress or click unlocks the audio while the voice is on', () => {
        render(true);

        fireEvent.keyDown(document, {key: 'Enter'});
        fireEvent.pointerDown(document);

        expect(narrator.unlock).toHaveBeenCalledTimes(2);
    });

    test('gestures do nothing while the voice is off', () => {
        const {rerender} = render(true);
        rerender({on: false});

        fireEvent.keyDown(document, {key: 'Enter'});

        expect(narrator.unlock).not.toHaveBeenCalled();
    });
});
