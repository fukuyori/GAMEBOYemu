\ The PPU of the DMG: modes, LY, LYC, the STAT line and its interrupts, OAM scan, the length of mode 3, and the
\ picture. Times are T-states (dots). The PPU moves from boundary to boundary of a line (dot 0, 80, the end of
\ mode 3, and dot 4 of line 153); each boundary is an event for the machine's loop, so that interrupts come at
\ their time. A line is drawn at the end of its mode 3; a write to a register during mode 3 first draws the pixels
\ that the screen has already shown. VRAM is RAM + $8000, OAM is RAM + $FE00.

VARIABLE LCDC VARIABLE STAT-EN VARIABLE SCY VARIABLE SCX VARIABLE LYC VARIABLE BGP VARIABLE OBP0 VARIABLE OBP1
VARIABLE WY VARIABLE WX
VARIABLE LINE      \ 0-153
VARIABLE LINE-T    \ the T-state of dot 0 of LINE
VARIABLE NEXT-DOT  \ the next boundary in the line
VARIABLE MODE VARIABLE LY VARIABLE LYC-FLAG VARIABLE STAT-LINE
VARIABLE FIRST-LINE \ the line after the LCD is turned on: no OAM scan, mode 0 instead of 2
VARIABLE WIN-Y     \ WY was equal to LY on a line of this frame
VARIABLE WLY       \ the line of the window
VARIABLE WIN-LINE  \ the window is on this line
VARIABLE M3        \ the length of mode 3 on this line
VARIABLE DRAWN     \ pixels of this line drawn
VARIABLE FRAME-DONE \ set at the start of V-blank
VARIABLE BLANK-FRAME     \ the first frame after the LCD is turned on is not shown
VARIABLE OAM-144    \ the first dots of line 144 also count as mode 2 for the STAT line (DMG)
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
 STAT-EN @ MODE @ CASE 0 OF 8 ENDOF 1 OF 16 ENDOF 2 OF 32 ENDOF 0 SWAP ENDCASE AND
 STAT-EN @ 64 AND LYC-FLAG @ AND OR STAT-EN @ 32 AND OAM-144 @ AND OR 0<> ;
: STAT-CHECK ( -- ) STAT-COND DUP STAT-LINE @ 0= AND IF R.IF @ 2 OR R.IF ! THEN STAT-LINE ! ;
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
\ the tile before the screen, so the first object at X 0 costs 11.
\ PEN-X and PEN-ADD keep, for each object in the order of drawing, its first pixel and its penalty, for PIXEL-DOT.
CREATE PEN-X 10 CELLS ALLOT CREATE PEN-ADD 10 CELLS ALLOT VARIABLE PEN#
: WIN-X ( -- x ) WX @ 7 - ; \ the first pixel of the window on the screen
: OBJ-PENALTY ( x last-tile -- n tile ) \ x is OAM X, 1-167; tiles of the window count from 4096
 SWAP 8 - { last sx }
 WIN-LINE @ sx WIN-X < 0= AND IF sx WIN-X - DUP 3 RSHIFT 4096 + SWAP 7 AND
 ELSE sx 8 + SCX @ 7 AND + DUP 3 RSHIFT SWAP 7 AND THEN { tile k }
 tile last = IF 6 ELSE 5 k - 0 MAX 6 + THEN tile ;
VARIABLE LAST-TILE
: MODE3-LENGTH ( -- n )
 0 PEN# ! -1 LAST-TILE ! 172 SCX @ 7 AND +
 WIN-LINE @ IF 6 + WX @ 0= SCX @ 7 AND 0<> AND IF 1- THEN THEN
 LCDC @ 2 AND 0= IF EXIT THEN
 OBJ# @ 0 ?DO I CELLS OBJS + @ OBJ-X DUP 168 < IF
  DUP LAST-TILE @ OBJ-PENALTY LAST-TILE ! ( n x pen )
  SWAP 8 - PEN-X PEN# @ CELLS + ! DUP PEN-ADD PEN# @ CELLS + ! 1 PEN# +! +
 ELSE DROP THEN LOOP ;
VARIABLE PIXEL-BASE 94 PIXEL-BASE ! \ the dot at which pixel 0 leaves the PPU, without SCX, window or objects (mealybug)
: PIXEL-DOT ( x -- dot ) \ when pixel x leaves the PPU
 DUP PIXEL-BASE @ + SCX @ 7 AND + OVER WIN-X < 0= WIN-LINE @ AND IF 6 + THEN
 PEN# @ 0 ?DO OVER PEN-X I CELLS + @ < 0= IF PEN-ADD I CELLS + @ + THEN LOOP NIP ;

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
: DRAW-PIXEL ( x -- )
 DUP BG-COLOUR DUP BG ! BGP @ SHADE LCDC @ 2 AND IF OVER SWAP OBJ-SHADE THEN
 SWAP PIXELS LINE @ WIDTH * + + C! ;
: DRAW-TO ( dot -- ) \ draws the pixels that have left the PPU before this dot of the line
 BEGIN DRAWN @ WIDTH < WHILE DRAWN @ PIXEL-DOT OVER < WHILE DRAWN @ DRAW-PIXEL 1 DRAWN +! REPEAT THEN DROP ;
: DRAW-REST ( -- ) BEGIN DRAWN @ WIDTH < WHILE DRAWN @ DRAW-PIXEL 1 DRAWN +! REPEAT ;
\ Before a write that changes the picture: the pixels shown until then
: CATCH-UP ( cycle -- ) MODE @ 3 = IF LINE-T @ - DRAW-TO ELSE DROP THEN ;

\ ---- Boundaries
: LINE-START ( -- ) \ dot 0
 FALSE OAM-EARLY ! LINE @ DUP LY ! 144 < IF
  LINE @ WY @ = IF TRUE WIN-Y ! THEN
  FIRST-LINE @ IF 0 MODE ! 80 ELSE 2 MODE ! 76 THEN 0 DRAWN !
 ELSE
  LINE @ 144 = IF 1 MODE ! R.IF @ 1 OR R.IF ! TRUE FRAME-DONE ! FALSE WIN-Y ! 0 WLY ! FALSE BLANK-FRAME !
   TRUE OAM-144 ! THEN
  LINE @ 144 = LINE @ 153 = OR IF 4 ELSE 452 THEN
 THEN NEXT-DOT ! LYC-CHECK STAT-CHECK ;
: MODE3-START ( -- )
 OAM-SCAN WIN-Y @ LCDC @ 33 AND 33 = AND WX @ 167 < AND WIN-LINE !
 FALSE LATE-M2 ! 3 MODE ! MODE3-LENGTH DUP M3 ! 80 + NEXT-DOT ! STAT-CHECK ;
: HBLANK-START ( -- )
 LINE-T @ NEXT-DOT @ + OAM-TO DRAW-REST WIN-LINE @ IF 1 WLY +! THEN 0 MODE ! 452 NEXT-DOT ! STAT-CHECK ;
: LY-EARLY ( -- ) \ dot 452: LY shows the next line, and LY=LYC is false until that line starts
 LINE @ 153 < IF LINE @ 1+ LY ! FALSE LYC-FLAG ! LINE @ 143 < LINE @ 153 = OR OAM-EARLY ! STAT-CHECK THEN
 456 NEXT-DOT ! ;
: NEXT-LINE ( -- )
 456 LINE-T +! FALSE FIRST-LINE ! LINE @ 1+ DUP 154 = IF DROP 0 THEN LINE ! 0 NEXT-DOT ! LINE-START ;
: PPU-STEP ( -- ) \ the boundary at NEXT-DOT
 NEXT-DOT @ CASE
  0 OF LINE-START ENDOF
  456 OF NEXT-LINE ENDOF
  76 OF TRUE LATE-M2 ! 80 NEXT-DOT ! ENDOF
  80 OF LINE @ 144 < IF MODE3-START ELSE 452 NEXT-DOT ! THEN ENDOF
  452 OF LY-EARLY ENDOF
  4 OF LINE @ 153 = IF 0 LY ! LYC-CHECK 456 ELSE 452 THEN NEXT-DOT ! FALSE OAM-144 ! STAT-CHECK ENDOF \ 153: LY 0 from dot 4
  DROP HBLANK-START 0 ENDCASE ;
: PPU-NEXT ( -- cycle ) LCD-ON? IF LINE-T @ NEXT-DOT @ + ELSE NEVER THEN ;
: PPU-TO ( cycle -- ) \ every boundary up to this cycle
 BEGIN DUP PPU-NEXT < 0= WHILE PPU-STEP REPEAT DROP ;

\ ---- Turning the LCD on and off
: LCD-OFF ( -- ) FALSE LATE-M2 ! FALSE OAM-144 ! FALSE OAM-EARLY ! 0 MODE ! 0 LY ! 0 LINE ! ;
: LCD-START ( cycle -- ) \ line 0 starts at this cycle, without OAM scan; that frame is not shown
 LINE-T ! 0 LINE ! 0 NEXT-DOT ! TRUE FIRST-LINE ! TRUE BLANK-FRAME ! FALSE WIN-Y ! 0 WLY ! 0 MODE ! 0 LY ! LYC-CHECK ;
