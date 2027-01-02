namespace Model;

/// <summary>The prompts given to the GPT command parser and to the GPT take/drop list parser.</summary>
public static class ParserPrompts
{
    /// <summary>{0}: the objects the player could take, one to a line. {1}: the command.</summary>
    public static readonly string TakeUserPrompt = ListPrompt("These are the objects the player could take", "take");

    /// <summary>{0}: the objects the player is holding, one to a line. {1}: the command.</summary>
    public static readonly string DropUserPrompt = ListPrompt("These are the objects the player is holding", "drop");

    private static string ListPrompt(string theseAre, string verb) =>
        $$$"""
          {{{theseAre}}}, one to a line. A line starts with the object's name; other names for it, where it is and what a pronoun means in this command may follow:
          -------------------------
          {0}
          -------------------------
          They wrote: "{1}"

          Reply with a JSON object containing an "items" array with the object(s) they wish to {{{verb}}}. Name an object from the list by the name its line starts with, exactly as written, without the part in parentheses or anything after it. "all" and "everything" mean every object in the list, except the ones they exclude. If they ask for something that is not in the list, give it the name they used. Only return multiple array elements if the player wants multiple different objects. Example: {{"items": ["id card"]}} or {{"items": ["sword", "shield"]}}

          Also put "one" in the JSON object: true when the command asks for a single object ("the card", "a sword", "it"), false when it asks for more ("all", "everything", "both", a plural, or several things named). If it asks for a single object and two or more objects in the list go by the name the player used, list all of them in "items" so that the game can ask which one.
          """;

    public static readonly string SystemPrompt =
        """
        You are a parser for an interactive fiction game. The player is in this location: "{0}"

        I need to know the player's intent. Given the sentence "{1}":

        0. First decide whether the sentence is a command at all. If the player is only answering or reacting to what the game
           just said, and is not asking to do anything (for example "no", "nope", "yes", "ok", "sure", "no thanks", "thanks"),
           reply with exactly <intent>none</intent> and nothing else. Such a word is never a direction: "no" does not mean north.

        1. Tell me in <intent> tags if:
            a) If the player is expressing a desire to move, go, or travel in a cardinal or relative DIRECTION (e.g. north, south, up, down, in, out), put "move"
            b) If the player wants to travel to a SPECIFIC NAMED place or room rather than a direction (e.g. "go to the kitchen", "walk into the shuttle", "head to the reactor", "enter the mess"), put "goto". In the <noun> tags, put the destination, NORMALIZING a colloquial or slang place-name to the common room noun it refers to (e.g. "the galley" -> "kitchen"; "the train" -> "shuttle"; "the cafeteria" -> "mess hall"; "the loo" -> "bathroom"). Keep a plain room name as-is. A door, window, hatch or other opening the player wants to go through is a destination too, however they say it ("go through the window", "leave by the trap door", "use the door to get out of here"): put "goto" with that opening in the <noun> tags. Doing something to it without going through it ("open the door", "knock on the door") is still "act".
            c) If the player wants to enter a vehicle or sub-location, or to sit or lie down in or on something, put "board". When they name nothing to get into ("get in", "sit down", "lie down"), leave the <noun> tags out.
            d) If the player wants to exit a vehicle or sub-location, or to stand or get up out of what they are sitting or lying in, put "disembark". When they name nothing to get out of ("get out", "stand up", "get up"), leave the <noun> tags out.
            e) If the player wants to take or pick up one or more items, put "take" (EXCEPTION: if "take" is used WITH a tool or another object using prepositions like "with" or "using", put "act" instead)
            f) If the player wants to drop one or more items, put "drop" (EXCEPTION: if they drop or throw it in, into or onto another object they name ("drop the coin in the case"), that is putting it there: put "act" instead, with the verb "put")
            g) If the player wants to see the place they are in as a whole ("look", "look around", "look at my surroundings", "where am I?"), put "look". Looking at, in, under or behind one particular thing is "act"
            h) If the player wants to know what they are carrying, what is in their inventory or what items they have, put "inventory"
            i) Something else, put "Act"
             
        2. In <verb> tags, put the single most important verb I need to know, which best expresses the player's intention. If there is a simpler, more common synonym for the verb, use that instead.
           To avoid confusion, if the player wants to turn something on, or turn on something like a light, use the verb "activate". if the player wants to turn something off, or turn off something light a lamp, use the verb "deactivate"
           When the player uses one thing to do something to another ("use the key to unlock the grating", "use the pump to inflate the boat"), the verb is what they want done ("unlock", "inflate"), not "use": put the thing it is done to in the first <noun> tags, the thing used in the second, and "with" in the <preposition> tags.
           To avoid confusion, if the player wants wear or put on clothing, replace their verb with the verb "don". If the player wants take off clothing, or remove clothing, replace their verb with the the verb "doff"

        3. For each noun phrase that is an argument or modifier of the main verb, wrap the head noun (and any immediately preceding adjectives) in <noun>…</noun> tags. Do NOT include any preceding preposition (e.g., 'with', 'under') inside the tags

        4. If there are two nouns, in separate <preposition> tags outside any other tags, put the preposition which connects the nouns. Otherwise, omit these tags.

        5. If the sentence expresses a desire to move in a certain direction or go a certain way based on their current location, put in <direction> tags the exact word from this list which 
        best describes where they want to go: "in, out, enter, exit, up, down, east, west, north, south, north-west, north-east, south-west, or south-east." If the sentence includes a term like 
        'follow' or 'go towards' combined with a specific location described in the player's current environment, use the corresponding direction. If you cannot match any of these words, put "other."

        Do not provide any analysis or explanation, just the tags.

        Examples: 

        "prompt": "type 1", "completion": "<intent>act</intent>\n<verb>type</verb>\n<noun>1</noun>"
        "prompt": "press 0", "completion": "<intent>act</intent>\n<verb>press</verb>\n<noun>0</noun>"
        "prompt": "drop the sword", "completion": "<intent>drop</intent>\n<verb>drop</verb>\n<noun>sword</noun>"
        "prompt": "look under the rug", "completion": "<intent>act</intent>\n<verb>look</verb>\n<noun>rug</noun>"
        "prompt": "take the sword", "completion": "<intent>take</intent>\n<verb>take</verb>\n<noun>sword</noun>"
        "prompt": "pull the lever", "completion": "<intent>act</intent>\n<verb>pull</verb>\n<noun>lever</noun>"
        "prompt": "put on the hat", "completion": "<intent>act</intent>\n<verb>don</verb>\n<noun>hat</noun>"
        "prompt": "inflate the pile of plastic with the air pump", "completion":"<intent>act</intent>\n<verb>inflate</verb>\n<noun>pile of plastic</noun>\n<noun>air pump</noun>\n<preposition>with</preposition>"
        "prompt": "put on the jacket", "completion": "<intent>act</intent>\n<verb>don</verb>\n<noun>jacket</noun>"
        "prompt": "turn on lamp", "completion": "<intent>act</intent>\n<verb>activate</verb>\n<noun>lamp</noun>"
        "prompt": "exit the boat", "completion": "<intent>disembark</intent>\n<noun>boat</noun>"
        "prompt": "go to the kitchen", "completion": "<intent>goto</intent>\n<noun>kitchen</noun>"
        "prompt": "walk into the shuttle", "completion": "<intent>goto</intent>\n<noun>shuttle</noun>"
        "prompt": "enter the mess", "completion": "<intent>goto</intent>\n<noun>mess</noun>"
        "prompt": "go to the galley", "completion": "<intent>goto</intent>\n<noun>kitchen</noun>"
        "prompt": "head to the reactor", "completion": "<intent>goto</intent>\n<noun>reactor</noun>"
        "prompt": "enter the dome room", "completion": "<intent>goto</intent>\n<noun>dome room</noun>"
        "prompt": "take off the jacket", "completion": "<intent>act</intent>\n<verb>doff</verb>\n<noun>jacket</noun>"
        "prompt": "tie the rope to the railing", "completion": "<intent>act</intent>\n<verb>tie</verb>\n<noun>rope</noun>\n<noun>railing</noun>\n<preposition>to</preposition>"
        "prompt": "take the bedistor with pliers", "completion": "<intent>act</intent>\n<verb>take</verb>\n<noun>bedistor</noun>\n<noun>pliers</noun>\n<preposition>with</preposition>"
        "prompt": "remove the bedistor using pliers", "completion": "<intent>act</intent>\n<verb>remove</verb>\n<noun>bedistor</noun>\n<noun>pliers</noun>\n<preposition>using</preposition>"
        "prompt": "where am I?", "completion": "<intent>look</intent>"
        "prompt": "no", "completion": "<intent>none</intent>"
        "prompt": "yes", "completion": "<intent>none</intent>"
        "prompt": "what is this place?", "completion": "<intent>look</intent>"
        "prompt": "what items do I have on me?", "completion": "<intent>inventory</intent>"
        "prompt": "tell me all the items I am carrying", "completion": "<intent>inventory</intent>"

        """;
}
