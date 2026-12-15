# Options the logic needs, in their own module so the logic can use them without importing options.py (which imports
# the entrances)
from Options import Choice, DefaultOnToggle, Toggle


class StartWithBow(DefaultOnToggle):
    """Start with the Reaper's Bow, like the normal game. Off: the Reaper's Bow is an item in the pool, and you can't
    shoot arrows until you find it. The Arrow Upgrade does nothing without it.
    Without Fire, lighting things needs arrows shot through fires that already burn (Ceramic Manor, the Estate entrance
    and Garden of Joy, the way from the Grove of Spirits door), the Frog King and the Offscreen Targeting Tricks need
    the bow. The Garden of Love pot puzzle takes the bow, the Rogue Daggers or the Hookshot."""

    internal_name = "start_with_bow"
    display_name = "Start With Bow"


class StartWeapon(Choice):
    """Choose which weapon you would like to start with. The others will be shuffled into the itempool as useful items. Note: Umbrella is a much worse weapon than the other 4, choose it at your own risk."""

    internal_name = "start_weapon"
    display_name = "Starting Weapon"
    option_sword = 0
    option_daggers = 1
    option_hammer = 2
    option_greatsword = 3
    option_umbrella = 4
    option_random_excluding_umbrella = 5
    default = option_sword


class RandomizePotPuzzle(Toggle):
    """Randomize which five pots of the Garden of Love chessboard open the secret garden, and in which order. The Old
    Photograph shows the new order (inspect it in the inventory), so it becomes a progression item and the secret garden
    (the Rusty Garden Trowel, its two hidden pots and the Green Tablet door) needs it in logic."""

    internal_name = "randomize_pot_puzzle"
    display_name = "Randomize Pot Puzzle"


# Archipelago only unpickles options from an options module (the WebHost sends them pickled), and options.py
# imports these classes, so let them be found there
StartWithBow.__module__ = __name__.rsplit(".", 1)[0] + ".options"
StartWeapon.__module__ = StartWithBow.__module__
RandomizePotPuzzle.__module__ = StartWithBow.__module__
