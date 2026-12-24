extends RefCounted

const CHARACTER_ID_SHIFT: int = 16
const SYSTEM_ID_SHIFT: int = 8
const PLAYER_META_SHIFT: int = 0

const CHARACTER_ID_WORD_MASK: int = 0xFFFF0000
const SYSTEM_ID_WORD_MASK: int = 0x0000FF00
const PLAYER_META_WORD_MASK: int = 0x000000FF

const HP_CRIT_LATCH: int = 1 << 0
const HP_SURGE_30_10S: int = 1 << 1
const COMBO_WINDOW_EXT: int = 1 << 2
const AEGIS_SECOND_WIND: int = 1 << 3
const LAST_HIT_TROPHY: int = 1 << 4
const HUD_OVERDRIVE_SYNC: int = 1 << 5
const IS_FASE2: int = 1 << 6
const ROW_READY: int = 1 << 7
const ENCOUNTER_LATCH_MASK: int = (
	HP_CRIT_LATCH |
	HP_SURGE_30_10S |
	COMBO_WINDOW_EXT |
	AEGIS_SECOND_WIND |
	HUD_OVERDRIVE_SYNC |
	IS_FASE2
)
const PERSISTENT_META_MASK: int = LAST_HIT_TROPHY
const CYCLE_META_MASK: int = ROW_READY
const ALL_FLAGS_MASK: int = 0xFF

static func pack_state_word(character_id: int, system_id: int, player_meta: int) -> int:
	assert(character_id >= 0 and character_id <= 0xFFFF)
	assert(system_id >= 0 and system_id <= 0xFF)
	assert(player_meta >= 0 and player_meta <= 0xFF)
	return ((character_id << CHARACTER_ID_SHIFT) |
		(system_id << SYSTEM_ID_SHIFT) |
		(player_meta << PLAYER_META_SHIFT)) & 0xFFFFFFFF

static func get_character_id(state_word: int) -> int:
	return (state_word & CHARACTER_ID_WORD_MASK) >> CHARACTER_ID_SHIFT

static func get_system_id(state_word: int) -> int:
	return (state_word & SYSTEM_ID_WORD_MASK) >> SYSTEM_ID_SHIFT

static func get_player_meta_flags(state_word: int) -> int:
	return (state_word & PLAYER_META_WORD_MASK) >> PLAYER_META_SHIFT

static func is_set(state_word: int, flag_mask: int) -> bool:
	return (get_player_meta_flags(state_word) & flag_mask) != 0

static func is_valid_flag_mask(flag_mask: int) -> bool:
	return flag_mask > 0 and flag_mask <= ALL_FLAGS_MASK and \
		(flag_mask & (flag_mask - 1)) == 0

static func with_flag(state_word: int, flag_mask: int, enabled: bool) -> int:
	assert(is_valid_flag_mask(flag_mask))
	var player_meta: int = get_player_meta_flags(state_word)
	if enabled:
		player_meta |= flag_mask
	else:
		player_meta &= ~flag_mask
	return ((state_word & ~PLAYER_META_WORD_MASK) | player_meta) & 0xFFFFFFFF

static func with_hysteresis(
	state_word: int,
	flag_mask: int,
	value: float,
	set_threshold: float,
	reset_threshold: float
) -> int:
	assert(is_valid_flag_mask(flag_mask))
	assert(is_finite(value) and is_finite(set_threshold) and is_finite(reset_threshold))
	assert(reset_threshold > set_threshold)
	var currently_set: bool = is_set(state_word, flag_mask)
	var should_set: bool = value < reset_threshold if currently_set else value <= set_threshold
	return with_flag(state_word, flag_mask, should_set)

static func clear_flags(state_word: int, flag_mask: int) -> int:
	assert(flag_mask > 0 and flag_mask <= ALL_FLAGS_MASK)
	return state_word & ~(flag_mask & PLAYER_META_WORD_MASK) & 0xFFFFFFFF

static func clear_encounter_latches(state_word: int) -> int:
	return clear_flags(state_word, ENCOUNTER_LATCH_MASK)

static func reset_presentation_word(state_word: int) -> int:
	return state_word & PERSISTENT_META_MASK
