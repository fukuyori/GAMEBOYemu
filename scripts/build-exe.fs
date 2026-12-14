\ Makes a stand-alone executable of the player with SAVESYS. From the repository root:
\   sigma scripts/build-exe.fs [FILE]
\ FILE: dist/gameboy by default (dist/gameboy.exe on Windows). The executable takes what play.fs takes:
\   dist/gameboy [--gray] game.gb       (dist/gameboy --help: the keys)
\ It needs no source files; it runs on the same operating system and CPU as the sigma that made it.
: NO-PLAY-START ;
INCLUDE emu/gb/play.fs
ALSO GB
: GB-MAIN ( -- ) \ the executable starts here: no argument shows the usage
 1 ARG NIP 0= IF USAGE EXIT THEN PLAY-ARGUMENT ;
: NAME-USAGE ( c-addr u -- ) 63 MIN USAGE-NAME PLACE ; \ the usage shows the executable's name
PREVIOUS
REQUIRE-EXTENSION ALSO EXTENSION
CREATE EXE-NAME 1024 ALLOT VARIABLE EXE#
: DEFAULT-NAME ( -- c-addr u )
 HOST-OS S" windows" COMPARE 0= IF S" dist/gameboy.exe" ELSE S" dist/gameboy" THEN ;
: BUILD ( -- )
 NEXT-ARG DUP 0= IF 2DROP DEFAULT-NAME THEN
 DUP 1000 > IF ." the file name is too long" CR 1 THROW THEN
 DUP EXE# ! EXE-NAME SWAP MOVE
 S" dist" 493 MKDIR-PARENTS DROP \ 0755; it may be there already
 EXE-NAME EXE# @ NAME-USAGE ['] GB-MAIN APP-ENTRY!
 S" SAVESYS " PAD SWAP MOVE EXE-NAME PAD 8 + EXE# @ MOVE PAD EXE# @ 8 + EVALUATE
 APP-ENTRY-OFF
 ." made " EXE-NAME EXE# @ TYPE CR ;
PREVIOUS
BUILD BYE
