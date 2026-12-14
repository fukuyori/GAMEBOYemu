\ The PPU of the DMG: modes, LY, LYC, the STAT line and its interrupts, OAM scan, the length of mode 3, and the
\ picture. Times are T-states (dots). The PPU moves from boundary to boundary of a line (dot 0, 80, the end of
\ mode 3, and dot 4 of line 153); each boundary is an event for the machine's loop, so that interrupts come at
\ their time. A line is drawn at the end of its mode 3: at once when no register of the picture was written while
\ its pixels were made, else dot by dot through the fetcher and the FIFOs (DRAW-EXACT). VRAM is RAM + $8000, OAM is
\ RAM + $FE00.

VARIABLE LCDC VARIABLE STAT-EN VARIABLE SCY VARIABLE SCX VARIABLE LYC VARIABLE BGP VARIABLE OBP0 VARIABLE OBP1
VARIABLE WY VARIABLE WX
VARIABLE LINE      \ 0-153
VARIABLE LINE-T    \ the T-state of dot 0 of LINE
VARIABLE NEXT-DOT  \ the next boundary in the line
VARIABLE MODE VARIABLE LY VARIABLE LYC-FLAG VARIABLE STAT-LINE
VARIABLE FIRST-LINE \ the line after the LCD is turned on: no OAM scan, mode 0 instead of 2
VARIABLE WIN-Y     \ WY was equal to LY on a line of this frame
VARIABLE WLY       \ the line of the window
VARIABLE WIN-LINE  \ the window is drawn on this line
VARIABLE WIN-TIME  \ the window makes mode 3 longer on this line: also with LCDC bit 0 off, not with WX 166
VARIABLE M3        \ the length of mode 3 on this line
VARIABLE FRAME-DONE \ set at the start of V-blank
VARIABLE BLANK-FRAME     \ the first frame after the LCD is turned on is not shown
VARIABLE OAM-IRQ    \ dot 452 to the end of a line before a line with mode 2 (and 144): the mode 2 source of the STAT line
VARIABLE M0-EARLY   \ the last 2 dots of mode 3 (not on the line after the LCD is turned on): mode 0 for the STAT line
VARIABLE QUIET-M0   \ mode 0 that is not a source of the STAT line: before mode 3 of the line after the LCD is turned
                    \ on, and from dot 452 of line 153
VARIABLE OAM-EARLY  \ dot 452 to the end of a line before a visible line: LY is new and OAM is already held
VARIABLE LATE-M2     \ dot 76 to 80 of mode 2: VRAM already cannot be read, OAM can be written again
VARIABLE OAM-HIDDEN \ OAM DMA ran during the OAM scan of this line: no objects
160 CONSTANT WIDTH 144 CONSTANT HEIGHT
CREATE PIXELS WIDTH HEIGHT * ALLOT PIXELS WIDTH HEIGHT * ERASE \ shades 0 (white) to 3 (black)

: LCD-ON? ( -- flag ) LCDC @ 128 AND 0<> ;
: VRAM@ ( address -- byte ) RAM + C@ ;

\ ---- The STAT line: the OR of the sources that STAT enables. An interrupt on each rising edge. While the LCD is
\ off, LY=LYC keeps its last value (it is compared again when the LCD is turned on) and the modes do not count.
: STAT-COND ( -- flag )
 LCD-ON? 0= IF STAT-EN @ 64 AND LYC-FLAG @ AND 0<> EXIT THEN
 STAT-EN @ MODE @ CASE 0 OF QUIET-M0 @ IF 0 ELSE 8 THEN ENDOF 1 OF 16 ENDOF 3 OF M0-EARLY @ 8 AND ENDOF 0 SWAP ENDCASE
 AND
 STAT-EN @ 64 AND LYC-FLAG @ AND OR STAT-EN @ 32 AND OAM-IRQ @ AND OR 0<> ;
: STAT-CHECK ( -- ) STAT-COND DUP STAT-LINE @ 0= AND IF 2 REQUEST THEN STAT-LINE ! ;
: LYC-CHECK ( -- ) LY @ LYC @ = LYC-FLAG ! ;
: LYC-WRITE ( byte -- ) LYC ! LCD-ON? IF LYC-CHECK STAT-CHECK THEN ;

\ ---- OAM scan: the first 10 objects on the line, then in the order of drawing (X, then OAM index)
CREATE OBJS 10 CELLS ALLOT VARIABLE OBJ#
: OBJ-HEIGHT ( -- n ) LCDC @ 4 AND IF 16 ELSE 8 THEN ;
: OBJ ( index -- address ) 4 * $FE00 + RAM + ;
: OBJ-X ( index -- x ) OBJ 1+ C@ ;
: BEFORE? ( a b -- flag ) \ object a is drawn over object b
 2DUP OBJ-X SWAP OBJ-X 2DUP = IF 2DROP < ELSE > NIP NIP THEN ;
VARIABLE ITEM VARIABLE POS
: SORT-OBJS ( -- ) \ insertion sort
 OBJ# @ 1 MAX 1 ?DO I CELLS OBJS + @ ITEM ! I POS !
  BEGIN POS @ 0> IF ITEM @ POS @ 1- CELLS OBJS + @ BEFORE? ELSE FALSE THEN WHILE
   POS @ 1- CELLS OBJS + @ POS @ CELLS OBJS + ! -1 POS +! REPEAT
  ITEM @ POS @ CELLS OBJS + ! LOOP ;
DEFER OAM-SCAN-HOOK ( from to -- hidden? ) \ the machine brings OAM up to date; true when OAM DMA used OAM then
:NONAME 2DROP FALSE ; IS OAM-SCAN-HOOK
DEFER OAM-TO ( cycle -- ) ' DROP IS OAM-TO \ the machine brings OAM up to this cycle
: OAM-SCAN ( -- )
 0 OBJ# ! LINE-T @ DUP 80 + OAM-SCAN-HOOK DUP OAM-HIDDEN ! IF EXIT THEN
 LINE @ 16 + OBJ-HEIGHT { y h }
 40 0 DO OBJ# @ 10 < IF
  I OBJ C@ DUP y SWAP - DUP 0< 0= SWAP h < AND NIP IF I OBJS OBJ# @ CELLS + ! 1 OBJ# +! THEN THEN LOOP
 SORT-OBJS ;
\ ---- The length of mode 3: 172 dots, SCX mod 8 more, 6 for the window, and for each object 6 plus the wait for the
\ background tile that holds its leftmost pixel (5 minus its place in that tile, once a tile); X 0 to 7 count as
\ the tile before the screen, so the first object at X 0 costs 11 (whatever SCX is: wilbertpol's
\ intr_2_mode0_timing_sprites_scx*).
: WIN-X ( -- x ) WX @ 7 - ; \ the first pixel of the window on the screen
: OBJ-PENALTY ( x last-tile -- n tile ) \ x is OAM X, 1-167; tiles of the window count from 4096
 SWAP 8 - { last sx }
 WIN-TIME @ sx WIN-X < 0= AND IF sx WIN-X - DUP 3 RSHIFT 4096 + SWAP 7 AND
 ELSE sx -8 = IF 0 0 ELSE sx 8 + SCX @ 7 AND + DUP 3 RSHIFT SWAP 7 AND THEN THEN { tile k }
 tile last = IF 6 ELSE 5 k - 0 MAX 6 + THEN tile ;
VARIABLE LAST-TILE
: MODE3-LENGTH ( -- n )
 -1 LAST-TILE ! 172 SCX @ 7 AND +
 WIN-TIME @ IF 6 + WX @ 0= SCX @ 7 AND 0<> AND IF 1+ THEN THEN
 LCDC @ 2 AND 0= IF EXIT THEN
 OBJ# @ 0 ?DO I CELLS OBJS + @ OBJ-X DUP 168 < IF
  LAST-TILE @ OBJ-PENALTY LAST-TILE ! +
 ELSE DROP THEN LOOP ;

\ ---- Drawing
: TILE-ROW ( tile row signed? -- lo hi ) \ the two bytes of a row of a tile
 >R SWAP R> IF DUP 128 AND 2* - 16 * $9000 + ELSE 16 * $8000 + THEN SWAP 2* + DUP VRAM@ SWAP 1+ VRAM@ ;
: COLOUR ( lo hi bit -- 0..3 ) TUCK RSHIFT 1 AND 2* >R RSHIFT 1 AND R> OR ;
: BG-COLOUR ( x -- 0..3 )
 LCDC @ 1 AND 0= IF DROP 0 EXIT THEN
 WIN-LINE @ OVER WIN-X < 0= AND IF
  WIN-X - LCDC @ 64 AND IF $9C00 ELSE $9800 THEN WLY @ 3 RSHIFT 32 * + OVER 3 RSHIFT + VRAM@ WLY @
 ELSE
  SCX @ + 255 AND LCDC @ 8 AND IF $9C00 ELSE $9800 THEN LINE @ SCY @ + 255 AND DUP >R 3 RSHIFT 32 * +
  OVER 3 RSHIFT + VRAM@ R>
 THEN ( x tile y ) 7 AND LCDC @ 16 AND 0= TILE-ROW ROT 7 AND 7 SWAP - COLOUR ;
VARIABLE ROW VARIABLE COL VARIABLE ATTR
: OBJ-COLOUR ( x obj -- 0..3 ) \ of this object at pixel x, 0 when it is not there
 OBJ >R R@ 1+ C@ 8 - - DUP 0< OVER 7 > OR IF DROP R> DROP 0 EXIT THEN COL !
 LINE @ 16 + R@ C@ - ROW ! R@ 3 + C@ ATTR !
 ATTR @ 64 AND IF OBJ-HEIGHT 1- ROW @ - ROW ! THEN
 ATTR @ 32 AND IF 7 COL @ - COL ! THEN
 R> 2 + C@ LCDC @ 4 AND IF 254 AND THEN ROW @ FALSE TILE-ROW 7 COL @ - COLOUR ;
: SHADE ( colour palette -- shade ) SWAP 2* RSHIFT 3 AND ;
VARIABLE BG
: OBJ-SHADE ( x shade -- shade ) \ the first object in the order of drawing with a colour at x decides
 OBJ# @ 0 ?DO OVER I CELLS OBJS + @ OBJ-COLOUR ?DUP IF
  I CELLS OBJS + @ OBJ 3 + C@ ATTR !
  ATTR @ 128 AND BG @ 0<> AND IF DROP ELSE NIP ATTR @ 16 AND IF OBP1 ELSE OBP0 THEN @ SHADE THEN LEAVE THEN LOOP NIP ;
: DRAW-PIXEL ( x -- ) \ white in the first frame after the LCD is turned on (little-things-gb's firstwhite)
 BLANK-FRAME @ IF 0 ELSE DUP BG-COLOUR DUP BG ! BGP @ SHADE LCDC @ 2 AND IF OVER SWAP OBJ-SHADE THEN THEN
 SWAP PIXELS LINE @ WIDTH * + + C! ;
: DRAW-REST ( -- ) WIDTH 0 DO I DRAW-PIXEL LOOP ; \ the line without writes in mode 3

\ ---- Writes in mode 3. The fetcher starts at dot 76 (mode 3 shows in STAT from 80) and the last pixel leaves at
\ 77 + the length of mode 3. A write to LCDC, SCY, SCX, BGP, OBP0, OBP1, WY or WX in that time is logged with its
\ dot; the registers as they were before it are kept at the first one. A line without writes is drawn at the end
\ of mode 3 pixel by pixel; a line with them by DRAW-EXACT, which works the fetcher and the FIFOs dot by dot and
\ plays the log. The times were found from the pictures of the mealybug-tearoom and AGE m3 tests (docs/emu/gb).
CREATE PREGS ' LCDC , ' SCY , ' SCX , ' BGP , ' OBP0 , ' OBP1 , ' WY , ' WX , \ the registers 0-7 of the log
8 CONSTANT PREG#
CREATE LINE-REGS PREG# CELLS ALLOT \ their values at the start of mode 3, when the line has writes
64 CONSTANT PLOG-MAX
CREATE PLOG PLOG-MAX 3 * CELLS ALLOT VARIABLE PLOG# 0 PLOG# ! \ dot, register 0-7, value
VARIABLE LOG-FROM VARIABLE LOG-UNTIL 0 LOG-UNTIL ! \ the cycles of this line whose writes are logged
: LOG-START ( -- ) \ dot 76 of a visible line: the fetcher starts (4 dots before mode 3)
 0 PLOG# ! LINE-T @ 76 + LOG-FROM ! NEVER LOG-UNTIL ! ;
: PREG ( n -- addr ) CELLS PREGS + @ EXECUTE ;
: SAVE-REGS ( -- ) PREG# 0 DO I PREG @ LINE-REGS I CELLS + ! LOOP ;
: PLOG-ENTRY ( i -- dot n byte ) 3 * CELLS PLOG + DUP @ OVER CELL+ @ ROT 2 CELLS + @ ;

\ The registers as three views: as at the dot before (0), at the dot (1) and at the dot after (2). A write at dot d
\ reaches the fetcher at d; the comparison of WX sees it a dot later, the palettes, the start of object fetches and
\ (for pixel 0 only) LCDC bits 0 and 1 a dot earlier.
CREATE VIEWS 3 PREG# * CELLS ALLOT CREATE VIEW-AT 3 CELLS ALLOT VARIABLE NEXT-WRITE
: V@ ( n view -- byte ) PREG# * + CELLS VIEWS + @ ;
: VIEW-STEP ( q i -- q flag ) \ applies the next write of the log to view i when it is at or before q
 >R VIEW-AT R@ CELLS + @ DUP PLOG# @ < IF PLOG-ENTRY ROT 3 PICK > IF 2DROP R> DROP FALSE EXIT THEN
  SWAP R@ PREG# * + CELLS VIEWS + ! 1 VIEW-AT R> CELLS + +! TRUE EXIT THEN DROP R> DROP FALSE ;
: VIEWS-TO ( dot -- ) \ the views up to dot - 1, dot, dot + 1
 1- 3 0 DO BEGIN I VIEW-STEP 0= UNTIL 1+ LOOP DROP ;
: NEXT-WRITE! ( -- ) \ the dot of the next write that view 0 has not taken; the views stay until 2 dots before it
 VIEW-AT @ DUP PLOG# @ < IF PLOG-ENTRY 2DROP ELSE DROP 100000 THEN NEXT-WRITE ! ;
VARIABLE XX   \ x of the next pixel out of the FIFO: from -8 - SCX mod 8 (the first fetch and the scroll are thrown away)
VARIABLE XN   \ SCX mod 8, taken at dot 82
VARIABLE FL VARIABLE FH VARIABLE F#   \ the background FIFO: its two planes (bit 7 first) and its pixels
CREATE OC 8 ALLOT CREATE OA 8 ALLOT VARIABLE OH \ the object FIFO: colour (0 empty) and attributes, ring from OH
VARIABLE FS   \ the step of the fetcher: 1 tile, 3 low, 5 high, 6 on: push when the FIFO is empty
VARIABLE FX   \ tiles fetched (background or window)
VARIABLE IN-WIN VARIABLE FIRST? VARIABLE OB VARIABLE OBJ-NOW VARIABLE PEND VARIABLE STEP-NOW
VARIABLE HELD VARIABLE W5 VARIABLE TRIG VARIABLE WIN# VARIABLE WROW
VARIABLE OUT-VIEW VARIABLE T-TILE VARIABLE T-LO VARIABLE T-HI VARIABLE O-LO VARIABLE O-HI
: R0 ( n -- byte ) 1 V@ ;
: WIN-START ( -- ) \ the window begins at XX: the FIFO is emptied and the fetcher starts again
 TRUE IN-WIN ! 0 F# ! XX @ -7 = XN @ 0<> AND IF -1 ELSE 0 THEN FS ! 0 FX ! XX @ TRIG !
 WIN# @ IF 1 WROW +! THEN 1 WIN# +! ;
: WIN-CHECK ( -- )
 XX @ 7 0 V@ 7 - = { match } 0 R0 32 AND W5 @ OR W5 !
 IN-WIN @ 0= WIN-Y @ AND 0 R0 33 AND 33 = AND match HELD @ OR AND XX @ -7 >= AND OB @ 0= AND FIRST? @ 0= AND IF
  WIN-START
 ELSE match XX @ TRIG @ <> AND F# @ 0= AND OB @ 0= AND FIRST? @ 0= AND WIN-Y @ AND W5 @ 0<> AND 0 R0 1 AND 0<> AND IF
  1 F# ! 0 FL ! 0 FH ! THEN THEN \ WX met at the start of a tile without starting the window: a pixel of colour 0
 match HELD ! ;
: BG-ROW ( -- row ) IN-WIN @ IF WROW @ ELSE LINE @ 1 R0 + THEN 7 AND ;
: FETCH-TILE ( -- )
 IN-WIN @ 0 R0 32 AND 0= AND IF FALSE IN-WIN ! THEN \ the window ends at the start of a tile
 IN-WIN @ IF 0 R0 64 AND IF $9C00 ELSE $9800 THEN WROW @ 255 AND 3 RSHIFT 32 * + FX @ 31 AND +
 ELSE 0 R0 8 AND IF $9C00 ELSE $9800 THEN LINE @ 1 R0 + 255 AND 3 RSHIFT 32 * + 2 R0 XN @ - 1+ FX @ 8 * + 3 RSHIFT 31 AND + THEN
 VRAM@ T-TILE ! ;
: TILE-NOW ( -- lo hi ) T-TILE @ BG-ROW 0 R0 16 AND 0= TILE-ROW ;
: FETCHER ( -- )
 FS @ 5 > IF FS @ STEP-NOW ! F# @ 0= OB @ 0= AND IF
   FIRST? @ IF 0 FL ! 0 FH ! FALSE FIRST? ! ELSE T-LO @ FL ! T-HI @ FH ! 1 FX +! THEN 8 F# ! 1 FS ! 0 STEP-NOW ! THEN EXIT THEN
 FS @ CASE 1 OF FETCH-TILE ENDOF 3 OF TILE-NOW DROP T-LO ! ENDOF 5 OF TILE-NOW NIP T-HI ! ENDOF ENDCASE
 FS @ STEP-NOW ! 1 FS +! ;
: OBJ-ROW ( -- tile row ) \ of OBJ-NOW, with the object size of now
 OBJ-NOW @ OBJ >R 0 R0 4 AND IF 16 ELSE 8 THEN LINE @ 16 + R@ C@ - R@ 3 + C@ 64 AND IF OVER 1- SWAP - THEN OVER 1- AND
 R> 2 + C@ ROT 16 = IF 254 AND THEN SWAP ;
: OBJ-MERGE ( -- ) \ the fetched object into the empty places of the object FIFO
 OBJ-NOW @ OBJ 3 + C@ ATTR ! 8 0 DO
  ATTR @ 32 AND IF I ELSE 7 I - THEN DUP O-HI @ SWAP RSHIFT 1 AND 2* SWAP O-LO @ SWAP RSHIFT 1 AND OR
  OH @ I + 7 AND DUP OC + C@ IF 2DROP ELSE TUCK OC + C! ATTR @ SWAP OA + C! THEN LOOP ;
: DUE? ( -- flag ) PEND @ OBJ# @ < IF PEND @ CELLS OBJS + @ OBJ-X 8 - XX @ > 0= ELSE FALSE THEN ;
: OBJECTS ( -- pop? ) \ the object fetches: they stop the pixels
 0 2 V@ 2 AND { on }
 OB @ IF 1 OB +! OB @ CASE 5 OF OBJ-ROW FALSE TILE-ROW DROP O-LO ! ENDOF
   7 OF OBJ-ROW FALSE TILE-ROW NIP O-HI ! OBJ-MERGE 0 OB ! ENDOF ENDCASE OB @ IF FALSE EXIT THEN THEN
 on 0= IF BEGIN DUE? WHILE 1 PEND +! REPEAT THEN \ objects off: passed without a fetch
 DUE? IF STEP-NOW @ 5 >= F# @ 0<> AND IF PEND @ CELLS OBJS + @ OBJ-NOW ! 1 PEND +! 1 OB ! THEN FALSE EXIT THEN TRUE ;
: POP ( dot -- ) \ the next pixel leaves the FIFOs
 DROP F# @ 0= IF EXIT THEN
 FH @ 7 RSHIFT 1 AND 2* FL @ 7 RSHIFT 1 AND OR FL @ 2* 255 AND FL ! FH @ 2* 255 AND FH ! -1 F# +!
 OH @ OC + C@ OH @ OA + C@ 0 OH @ OC + C! OH @ 1+ 7 AND OH ! { c oc oa }
 XX @ 0< IF 1 XX +! EXIT THEN
 XX @ 0= IF 2 ELSE 1 THEN OUT-VIEW !
 0 OUT-VIEW @ V@ 1 AND IF c ELSE 0 THEN BG !
 BG @ 3 2 V@ XX @ IF 3 1 V@ OR THEN SHADE \ BGP: on the dot of the write the old and the new value together
 oc 0 OUT-VIEW @ V@ 2 AND 0<> AND oa 128 AND BG @ 0<> AND 0= AND IF DROP oc oa 16 AND IF 5 ELSE 4 THEN 2 V@ SHADE THEN
 PIXELS LINE @ WIDTH * + XX @ + C! 1 XX +! ;
: EXACT-DOT ( dot -- )
 DUP NEXT-WRITE @ 2 - > IF DUP VIEWS-TO NEXT-WRITE! THEN DUP 82 = IF 2 R0 7 AND DUP XN ! -8 SWAP - XX ! THEN
 WIN-CHECK FETCHER OBJECTS IF POP ELSE DROP THEN ;
\ The 7 dots after a push, when nothing happens in them (no write, no object, no window, not the end of the line):
\ the fetch of the next tile and 7 pixels at once, with the registers as they are.
: QUIET? ( dot -- flag )
 FS @ 1 = F# @ 7 = AND OB @ 0= AND HELD @ 0= AND OVER 82 >= AND SWAP 8 + NEXT-WRITE @ < AND
 XX @ 6 + WIDTH < AND 7 0 V@ 7 - XX @ - 7 U< 0= AND
 PEND @ OBJ# @ < IF PEND @ CELLS OBJS + @ OBJ-X 8 - XX @ 6 + > AND THEN ;
VARIABLE Q-BGON VARIABLE Q-OBJON VARIABLE Q-BGP
: OBJ-OVER ( bg-colour shade oc oa -- shade ) \ the object pixel oc over the background, when it shows
 DUP 128 AND 4 PICK 0<> AND IF 2DROP NIP EXIT THEN 16 AND IF 5 ELSE 4 THEN 2 V@ SHADE NIP NIP ;
: QUIET-POP ( -- ) \ a pixel with the registers of QUIET-DOTS
 FH @ 7 RSHIFT 1 AND 2* FL @ 7 RSHIFT 1 AND OR Q-BGON @ AND FL @ 2* 255 AND FL ! FH @ 2* 255 AND FH ! -1 F# +!
 DUP Q-BGP @ SHADE OH @ OC + C@ DUP 0<> Q-OBJON @ 0<> AND IF OH @ OA + C@ OBJ-OVER ELSE DROP NIP THEN
 0 OH @ OC + C! OH @ 1+ 7 AND OH !
 XX @ 0< IF DROP ELSE PIXELS LINE @ WIDTH * + XX @ + C! THEN 1 XX +! ;
: QUIET-DOTS ( -- )
 0 R0 32 AND W5 @ OR W5 ! FETCH-TILE TILE-NOW T-HI ! T-LO ! 6 FS ! 6 STEP-NOW !
 0 1 V@ 1 AND IF 3 ELSE 0 THEN Q-BGON ! 0 1 V@ 2 AND Q-OBJON ! 3 2 V@ Q-BGP !
 XX @ 0= IF QUIET-POP 1 ELSE 0 THEN 7 SWAP ?DO QUIET-POP LOOP ;
: DRAW-EXACT ( -- ) \ the line from LINE-REGS and the log; WIN# is the windows started
 PREG# 0 DO LINE-REGS I CELLS + @ DUP VIEWS I CELLS + ! DUP VIEWS PREG# I + CELLS + ! VIEWS PREG# 2* I + CELLS + ! LOOP
 VIEW-AT 3 CELLS ERASE NEXT-WRITE! 2 R0 7 AND DUP XN ! -8 SWAP - XX ! 0 F# ! OC 8 ERASE 0 OH ! 0 FS ! 0 FX ! FALSE IN-WIN !
 TRUE FIRST? ! 0 OB ! 0 PEND ! 0 STEP-NOW ! FALSE HELD ! FALSE W5 ! -1000 TRIG ! 0 WIN# ! WLY @ WROW !
 76 BEGIN XX @ WIDTH < OVER 500 < AND WHILE DUP EXACT-DOT DUP QUIET? IF QUIET-DOTS 8 ELSE 1 THEN + REPEAT DROP ;
: LINE-DRAW ( -- ) \ at the end of mode 3
 PLOG# @ BLANK-FRAME @ 0= AND IF DRAW-EXACT WIN# @ ELSE DRAW-REST WIN-LINE @ 1 AND THEN WLY +! ;
DEFER DRAW-LINE ( -- ) ' LINE-DRAW IS DRAW-LINE \ (a hook for the tests)
: LOG-WRITE ( byte n cycle -- ) \ before a write of byte to register n
 DUP LOG-UNTIL @ > OVER LOG-FROM @ < OR LCD-ON? 0= OR PLOG# @ PLOG-MAX < 0= OR IF DROP 2DROP EXIT THEN
 PLOG# @ 0= IF SAVE-REGS THEN
 LINE-T @ - PLOG PLOG# @ 3 * CELLS + DUP >R ! R@ CELL+ ! R> 2 CELLS + ! 1 PLOG# +! ;

\ ---- Boundaries
: LINE-START ( -- ) \ dot 0
 FALSE OAM-EARLY ! LINE @ 0= FIRST-LINE @ 0= AND OAM-IRQ ! LINE @ DUP LY ! 144 < IF
  LINE @ WY @ = IF TRUE WIN-Y ! THEN
  FIRST-LINE @ IF 0 MODE ! 80 ELSE 2 MODE ! OAM-IRQ @ IF 4 ELSE 76 THEN THEN
 ELSE
  LINE @ 144 = IF 1 MODE ! TRUE FRAME-DONE ! FALSE WIN-Y ! 0 WLY ! FALSE BLANK-FRAME ! THEN
  LINE @ 153 = IF 4 ELSE 452 THEN
 THEN NEXT-DOT ! LYC-CHECK STAT-CHECK ;
: M3-READ-END ( -- dot ) \ reads see mode 0 from this dot: 3 dots before the end of mode 3, 1 on the first line
 77 M3 @ + FIRST-LINE @ IF 2 + THEN ;
: MODE3-START ( -- )
 OAM-SCAN WIN-Y @ LCDC @ 33 AND 33 = AND WX @ 167 < AND WIN-LINE !
 WIN-Y @ LCDC @ 32 AND 0<> AND WX @ 166 < AND WIN-TIME !
 FALSE LATE-M2 ! FALSE QUIET-M0 ! 3 MODE ! MODE3-LENGTH DUP M3 ! 80 + FIRST-LINE @ 0= IF 2 - THEN NEXT-DOT !
 STAT-CHECK FIRST-LINE @ IF LOG-START THEN LINE-T @ 78 + M3 @ + LOG-UNTIL ! ;
: HBLANK-START ( -- )
 LINE-T @ NEXT-DOT @ + OAM-TO DRAW-LINE 0 MODE ! FALSE M0-EARLY ! 452 NEXT-DOT ! STAT-CHECK ;
: MODE3-END ( -- ) \ 2 dots before the end of mode 3 the STAT line sees mode 0 (but not after the LCD is turned on)
 M0-EARLY @ FIRST-LINE @ OR IF HBLANK-START ELSE TRUE M0-EARLY ! STAT-CHECK M3 @ 80 + NEXT-DOT ! THEN ;
: LY-EARLY ( -- ) \ dot 452: LY shows the next line, and LY=LYC is false until that line starts; the mode 2
 \ source of the STAT line rises before lines 1-144 (line 0 has it at dots 0-3); line 153 ends in mode 0
 LINE @ 153 < IF LINE @ 1+ LY ! FALSE LYC-FLAG ! LINE @ 143 < OAM-EARLY ! LINE @ 144 < OAM-IRQ !
 STAT-CHECK 454 ELSE 0 MODE ! TRUE QUIET-M0 ! TRUE OAM-EARLY ! STAT-CHECK 456 THEN NEXT-DOT ! ;
: LYC-EARLY ( -- ) \ dot 454: LY=LYC for the next line; before line 144 also V-blank: mode 1 and interrupt 0 (a
 \ halted CPU sees a request 2 dots later than a running one; the reads at 452 and 456 cannot tell this from dot 0)
 LYC-CHECK LINE @ 143 = IF 1 MODE ! 1 REQUEST THEN STAT-CHECK 456 NEXT-DOT ! ;
: NEXT-LINE ( -- )
 456 LINE-T +! FALSE FIRST-LINE ! LINE @ 1+ DUP 154 = IF DROP 0 THEN LINE ! 0 NEXT-DOT ! LINE-START ;
: PPU-STEP ( -- ) \ the boundary at NEXT-DOT
 NEXT-DOT @ CASE
  0 OF LINE-START ENDOF
  456 OF NEXT-LINE ENDOF
  76 OF TRUE LATE-M2 ! 80 NEXT-DOT ! LOG-START ENDOF
  80 OF LINE @ 144 < IF MODE3-START ELSE 452 NEXT-DOT ! THEN ENDOF
  452 OF LY-EARLY ENDOF
  454 OF LYC-EARLY ENDOF
  4 OF LINE @ 0= IF FALSE OAM-IRQ ! STAT-CHECK 76 ELSE \ the mode 2 source of line 0 falls
   LINE @ 153 = IF 0 LY ! FALSE LYC-FLAG ! STAT-CHECK 6 ELSE 452 THEN THEN NEXT-DOT ! ENDOF
  6 OF LYC-CHECK STAT-CHECK 452 NEXT-DOT ! ENDOF \ line 153: LY=LYC is false from dot 4, compares 0 from dot 6
  DROP MODE3-END 0 ENDCASE ;
: PPU-NEXT ( -- cycle ) LCD-ON? IF LINE-T @ NEXT-DOT @ + ELSE NEVER THEN ;
: PPU-TO ( cycle -- ) \ every boundary up to this cycle
 BEGIN DUP PPU-NEXT < 0= WHILE PPU-NEXT EVENT-T ! PPU-STEP REPEAT DROP ;

\ ---- Turning the LCD on and off
: LCD-OFF ( -- ) 0 PLOG# ! 0 LOG-UNTIL ! FALSE LATE-M2 ! FALSE OAM-IRQ ! FALSE QUIET-M0 ! FALSE M0-EARLY ! FALSE OAM-EARLY ! 0 MODE ! 0 LY ! 0 LINE ! ;
: LCD-START ( cycle -- ) \ line 0 starts at this cycle, without OAM scan; that frame is not shown
 LINE-T ! 0 LINE ! 0 NEXT-DOT ! TRUE FIRST-LINE ! TRUE BLANK-FRAME ! FALSE WIN-Y ! 0 WLY ! 0 MODE ! 0 LY ! LYC-CHECK
 TRUE QUIET-M0 ! ;
