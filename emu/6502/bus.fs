\ 6502 memory: 64 KiB of 256 pages of 256 bytes. Instructions are read like data.
\ Each table has one cell for each page: host address of the page minus its guest address,
\ so that entry + guest address is the host address of the byte. 0 in the read or write table
\ means that the page is not plain memory, and the I/O word is called.
\ Host addresses in Sigma start above 65535, so a real entry is never 0.
CREATE RAM 65536 ALLOT RAM 65536 ERASE \ zero page and stack are always its first 512 bytes
CREATE READ-PAGES 256 CELLS ALLOT
CREATE WRITE-PAGES 256 CELLS ALLOT

VARIABLE CYCLES      \ cycles since the start
VARIABLE IO-READ-XT  \ ( address -- byte )
VARIABLE IO-WRITE-XT \ ( byte address -- )
VARIABLE IO-CYCLE    \ for both: the cycle of this access; the first cycle of all is 0

: PAGE-ENTRY! ( host page table -- ) OVER CELLS + >R 8 LSHIFT - R> ! ;
: MAP-READ ( host page -- ) READ-PAGES PAGE-ENTRY! ;
\ A page with plain writes must have plain reads, too, of the same or of other memory.
: MAP-WRITE ( host page -- ) WRITE-PAGES PAGE-ENTRY! ;
: MAP-RAM ( host page count -- )
 0 ?DO 2DUP MAP-READ 2DUP MAP-WRITE 1+ SWAP 256 + SWAP LOOP 2DROP ;
: MAP-ROM ( host page count -- ) \ writes go to the I/O word
 0 ?DO 2DUP MAP-READ DUP CELLS WRITE-PAGES + 0 SWAP ! 1+ SWAP 256 + SWAP LOOP 2DROP ;
: MAP-IO ( page count -- )
 0 ?DO DUP CELLS READ-PAGES + 0 SWAP ! DUP CELLS WRITE-PAGES + 0 SWAP ! 1+ LOOP DROP ;

: NO-IO-READ ( address -- byte ) DROP 0 ;
: NO-IO-WRITE ( byte address -- ) 2DROP ;
: BUS-RESET ( -- ) \ 64 KiB of RAM, no I/O
 RAM 0 256 MAP-RAM ['] NO-IO-READ IO-READ-XT ! ['] NO-IO-WRITE IO-WRITE-XT ! ;
BUS-RESET

\ CPU words add the cycles of an instruction before its data accesses. "back" counts from there:
\ 1 is the last cycle of the instruction. Instruction bytes are read before that, with back 0 or less.
: IO-READ ( address back -- byte ) CYCLES @ SWAP - IO-CYCLE ! IO-READ-XT @ EXECUTE ;
: IO-WRITE ( byte address back -- ) CYCLES @ SWAP - IO-CYCLE ! IO-WRITE-XT @ EXECUTE ;
: READ-ENTRY ( address -- entry ) 8 RSHIFT CELLS READ-PAGES + @ ;
: WRITE-ENTRY ( address -- entry ) 8 RSHIFT CELLS WRITE-PAGES + @ ;
: READ ( address -- byte ) DUP 8 RSHIFT CELLS READ-PAGES + @ DUP IF + C@ ELSE DROP 1 IO-READ THEN ;
: WRITE ( byte address -- ) DUP 8 RSHIFT CELLS WRITE-PAGES + @ DUP IF + C! ELSE DROP 1 IO-WRITE THEN ;
: READ-BACK ( address back -- byte ) OVER READ-ENTRY ?DUP IF NIP + C@ ELSE IO-READ THEN ;

\ Reads whose value the CPU does not use. Only I/O can notice them.
: DISCARD-READ ( address back -- ) OVER READ-ENTRY IF 2DROP ELSE IO-READ DROP THEN ;

\ Indexed addresses come as the low byte plus the index (0-510) and the high byte times 256.
\ The CPU first uses the address without the carry.
: NO-CARRY ( low high -- low high address ) 2DUP SWAP 255 AND + ;
: CROSSED ( low high -- low high ) 1 CYCLES +! NO-CARRY 2 DISCARD-READ ;
: WRITE-INDEXED ( byte low high -- )
 OVER 255 > IF NO-CARRY 2 DISCARD-READ + 65535 AND WRITE EXIT THEN
 + DUP 8 RSHIFT CELLS WRITE-PAGES + @ DUP IF + C! ELSE DROP DUP 2 DISCARD-READ 1 IO-WRITE THEN ;
: CHANGE-INDEXED ( low high -- address ) NO-CARRY 4 DISCARD-READ + 65535 AND ;

\ Instructions that change memory write the old value before the new one.
: READ-CHANGE ( address -- byte )
 DUP 3 READ-BACK OVER WRITE-ENTRY IF NIP ELSE TUCK SWAP 2 IO-WRITE THEN ;
