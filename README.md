# elevatorredux

a mod for [gamble with your friends](https://store.steampowered.com/app/3892270/Gamble_With_Your_Friends/).

made this because my friends and i kept wanting to gamble on different levels. the machines we
wanted were never all on the same floor, so someone always got left out when the elevator moved.
now the elevator goes with only some people aboard and whoever stays behind keeps playing on a
floor that still works.

[thunderstore page](https://thunderstore.io/c/gamble-with-your-friends/p/callbacked/ElevatorRedux/)
· player-facing readme is in [package/](package/README.md)

## layout

```
src/ElevatorRedux/
  Plugin.cs           entry point
  ModConfig.cs        tunables
  ModRuntime.cs       session lifecycle, network handlers, hud
  FloorTracker.cs     who is on which floor, server authoritative
  ElevatorAccess.cs   typed access to ElevatorManager's private fields
  Net/                the snapshot message + the unmodded client gate
  Visibility/         floor and player hiding, with save/restore
  Patches/            13 harmony patches, one file per subsystem
tools/VerifyPatchTargets/   checks every patch target still exists
package/                    thunderstore manifest, readme, changelog, icon
```

## building

needs the .NET 8 SDK

```bash
pwsh ./build.ps1
```

builds, verifies patch targets against the installed game, writes `dist/ElevatorRedux-<version>.zip`.
install it with r2modman via settings, import local mod.

game installed elsewhere? pass `-GameManaged "<path>/Gamble With Your Friends_Data/Managed"` and set
the same path as `GameManaged` in `src/ElevatorRedux/ElevatorRedux.csproj`.

## the patch verifier

a harmony patch aimed at a method that no longer exists throws at load and takes the mod down with
it, and game updates are what cause that. the verifier reads the patch attributes out of the built
dll, plus the private members reached by reflection, and checks them against the game assemblies, so
a break shows up at build time. on the v1.0.30 update it pinned the damage to one line in seconds.

```bash
dotnet run --project tools/VerifyPatchTargets -c Release -- "src/ElevatorRedux/bin/Release/ElevatorRedux.dll" "<game>/Gamble With Your Friends_Data/Managed"
```

third arg optionally takes a CaseOpening.dll to verify the compat shim too (the mod reaches into
[caseopening](https://thunderstore.io/c/gamble-with-your-friends/p/Syd4r/CaseOpening/) by name at
runtime to keep its per-machine render layers from clashing and to fix its end of round crash, so
those reflection targets can't be typo checked any other way).

## testing

ran it with friends over many sessions before publishing. the split floor stuff, items staying with
whoever stayed behind, the day end trip back to the lobby and the go home limo all came out of
things that actually went wrong while playing, not from guessing.

## on the bugs this works around

a couple of the fixes in here are for other people's code. the game has an inverted null check in
`GameBase` that stops it ever repairing a missing `gameFeedbacks` reference, and caseopening hands
out render layers without checking whether one is already taken. neither is a security issue, they
are just bugs, and what this mod does about them is patch around them at runtime on your own
machine.

and i reckon since my friends and I were playing with a particular mod list in mind, patching it via this mod was the easiest way to get a session going without having to disable the other mods we wanted to run

## note

opus 5 wrote most of the code here. i directed it, decided what was worth fixing and what to leave
alone, reviewed what came back and played it with friends to find out what was actually broken. the
thing it was genuinely good for was reading the decompiled game much faster than i would have, which
is how the real reason the old mod kept falling over got found, and the build time patch target
verification came out of the same idea.
