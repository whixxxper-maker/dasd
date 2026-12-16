typedef unsigned int Address;
typedef unsigned int U32;
typedef unsigned short U16;
typedef unsigned char U8;
typedef struct { float x, y; } Vec2;
typedef struct { float x, y, z; } Vec3;

#define STATE_RVA 0x1dd100
#define TEXT_RVA 0x1ef800
#define FN(base, offset, type) ((type)((base) + (offset)))
#define GAME(address, type) ((type)(address))
#define FIELD(pointer, offset, type) (*(type *)((Address)(pointer) + (offset)))

/* UI owns page/input, simulation owns markers. Commands cross that boundary
   through one atomic exchange, including STOP and shutdown cleanup. */
typedef struct {
    U32 page;
    char input[8];
    volatile U32 command;
    volatile U32 requested_id;
    volatile U32 error;
    volatile U32 active;
    U32 tracked_id;
    Address network;
    Address identity;
    char name[32];
    Vec3 position;
    U32 has_position;
    U32 source;
    U32 blip_owned;
    int blip;
    U32 checkpoint_owned;
} FindState;

extern void original_misc(float x);

static FindState *state(Address base) { return (FindState *)(base + STATE_RVA); }
static const char *text(Address base, unsigned index) { return (const char *)(base + TEXT_RVA + index * 64); }
static int readable(Address base, Address pointer, unsigned size) {
    return FN(base, 0x1c3080, int (*)(Address, unsigned, int))(pointer, size, 0);
}
static int valid_position(Vec3 *position) {
    U32 *bits = (U32 *)position;
    for (int index = 0; index < 3; ++index) {
        if ((bits[index] & 0x7fffffff) >= 0x7f800000) return 0;
    }
    if (position->x < -1000000.f || position->x > 1000000.f ||
        position->y < -1000000.f || position->y > 1000000.f ||
        position->z < -1000000.f || position->z > 1000000.f) return 0;
    return position->x != 0.f || position->y != 0.f || position->z != 0.f;
}

static Address player_pool(Address base, Address *network) {
    typedef Address (__attribute__((stdcall)) *GetModule)(const char *);
    Address samp = (*(GetModule *)(base + 0x1ae3e4))(text(base, 16));
    if (!readable(base, samp, 0x1000) || FIELD(samp, 0, U16) != 0x5a4d) return 0;
    U32 pe = FIELD(samp, 0x3c, U32);
    if (pe >= 0x800 || FIELD(samp + pe, 0, U32) != 0x4550 ||
        FIELD(samp + pe, 0x28, U32) != 0xfdb60 || FIELD(samp + pe, 0x50, U32) != 0x2be000) return 0;
    if (!readable(base, samp + 0x2aca24, 4)) return 0;
    *network = FIELD(samp, 0x2aca24, Address);
    if (!readable(base, *network, 0x3e2) || FIELD(*network, 0x3cd, U32) != 5) return 0;
    Address pools = FIELD(*network, 0x3de, Address);
    if (!readable(base, pools, 12)) return 0;
    Address pool = FIELD(pools, 8, Address);
    return readable(base, pool, 0x1f86) ? pool : 0;
}

static Address player_info(Address base, Address pool, unsigned id) {
    if (id > 1003 || FIELD(pool, 0, U16) == id || FIELD(pool, 0xfd6 + id * 4, U32) != 1) return 0;
    Address info = FIELD(pool, 0x26 + id * 4, Address);
    return readable(base, info, 0x2c) ? info : 0;
}

static int copy_name(Address base, Address info, char *output) {
    U32 length = FIELD(info, 0x24, U32);
    U32 capacity = FIELD(info, 0x28, U32);
    Address name = capacity < 16 ? info + 0x14 : FIELD(info, 0x14, Address);
    if (!length || length > 28 || capacity < length || !readable(base, name, length + 1)) return 0;
    for (unsigned index = 0; index < length; ++index) {
        U8 value = FIELD(name, index, U8);
        if (value < 32 || value == 127) return 0;
        output[index] = value;
    }
    output[length] = 0;
    return FIELD(name, length, U8) == 0;
}

static int same_name(const char *first, const char *second) {
    for (unsigned index = 0; index < 32; ++index) {
        if (first[index] != second[index]) return 0;
        if (!first[index]) return 1;
    }
    return 0;
}

static unsigned fetch_position(Address base, Address info, unsigned id, Vec3 *output) {
    Address remote = FIELD(info, 8, Address);
    if (!readable(base, remote, 0x1fd) || FIELD(remote, 0, U16) != id) return 0;
    Address samp_ped = FIELD(remote, 4, Address);
    if (readable(base, samp_ped, 0x2a8)) {
        Address ped = FIELD(samp_ped, 0x2a4, Address);
        if (readable(base, ped, 0x1c)) {
            Address matrix = FIELD(ped, 0x14, Address);
            Address position = matrix ? matrix + 0x30 : ped + 4;
            if (readable(base, position, 12)) {
                *output = *(Vec3 *)position;
                if (valid_position(output)) return 1;
            }
        }
    }
    /* Confirmed from the installed DL SetMarkerPosition implementation.
       These are cached coordinates supplied to this client by SA-MP. */
    if (FIELD(remote, 0x1e9, U32) == 1) {
        output->x = (float)FIELD(remote, 0x1ed, int);
        output->y = (float)FIELD(remote, 0x1f1, int);
        output->z = (float)FIELD(remote, 0x1f5, int);
        if (valid_position(output)) return 2;
    }
    return 0;
}

static U32 checkpoint_id(Address base) { return base ^ 0x46494e44; }
static Address owned_checkpoint(Address base) {
    for (unsigned index = 0; index < 32; ++index) {
        Address checkpoint = 0xc7f158 + index * 0x38;
        if (FIELD(checkpoint, 2, U8) && FIELD(checkpoint, 4, U32) == checkpoint_id(base) && FIELD(checkpoint, 0, U16) == 0) return checkpoint;
    }
    return 0;
}
static int free_checkpoint(void) {
    for (unsigned index = 0; index < 32; ++index) {
        if (FIELD(0xc7f158 + index * 0x38, 0, U16) == 0x101) return 1;
    }
    return 0;
}

void find_stop(Address base) {
    FindState *find = state(base);
    if (find->blip_owned) {
        int index = GAME(0x582870, int (*)(int))(find->blip);
        if (index >= 0 && index < 175) GAME(0x587ce0, void (*)(int))(find->blip);
    }
    if (find->checkpoint_owned && owned_checkpoint(base)) GAME(0x722fc0, void (*)(U32, U16))(checkpoint_id(base), 0);
    find->active = 0;
    find->blip_owned = 0;
    find->checkpoint_owned = 0;
    find->has_position = 0;
    find->source = 0;
    find->identity = 0;
}

static void update_markers(Address base) {
    FindState *find = state(base);
    if (!find->has_position) return;
    int index = find->blip_owned ? GAME(0x582870, int (*)(int))(find->blip) : -1;
    if (index < 0 || index >= 175) {
        find->blip_owned = 0;
        find->blip = GAME(0x583820, int (*)(int, Vec3, U32, int, const char *))(4, find->position, 0, 3, (const char *)0);
        index = GAME(0x582870, int (*)(int))(find->blip);
        if (index >= 0 && index < 175) {
            find->blip_owned = 1;
            GAME(0x583d70, void (*)(int, int))(find->blip, 53);
            GAME(0x583ab0, void (*)(int, U32))(find->blip, 0);
        }
    }
    if (find->blip_owned) *(Vec3 *)(0xba86f0 + index * 0x28 + 8) = find->position;
    Address checkpoint = owned_checkpoint(base);
    find->checkpoint_owned = checkpoint != 0;
    if (checkpoint) {
        GAME(0x722900, void (*)(U32, Vec3 *))(checkpoint_id(base), &find->position);
    } else if (free_checkpoint()) {
        Vec3 direction = find->position;
        direction.z += 1.f;
        Address created = GAME(0x722c40, Address (*)(U32, U16, Vec3 *, Vec3 *, float, U8, U8, U8, U8, U16, float, short))
            (checkpoint_id(base), 0, &find->position, &direction, 3.f, 255, 0, 0, 128, 1024, .25f, 0);
        find->checkpoint_owned = created != 0 && owned_checkpoint(base) == created;
    }
}

void find_tick(Address base) {
    FindState *find = state(base);
    unsigned command = __atomic_exchange_n(&find->command, 0, __ATOMIC_ACQ_REL);
    if (FIELD(base, 0x213a00, U8)) {
        find_stop(base);
        find->page = 0;
        return;
    }
    if (command == 2) { find_stop(base); find->error = 4; }
    if (!find->active && command != 1) return;
    Address network = 0;
    Address pool = player_pool(base, &network);
    if (!pool) { find_stop(base); find->error = 3; return; }
    if (command == 1) {
        unsigned id = find->requested_id;
        if (id > 1003) { find->error = 1; return; }
        if (FIELD(pool, 0, U16) == id) { find->error = 5; return; }
        Address info = player_info(base, pool, id);
        char name[32];
        if (!info || !copy_name(base, info, name)) { find->error = 2; return; }
        find_stop(base);
        find->tracked_id = id;
        find->network = network;
        find->identity = info;
        for (unsigned index = 0; index < 32; ++index) {
            find->name[index] = name[index];
            if (!name[index]) break;
        }
        find->active = 1;
        find->error = 0;
    }
    Address info = player_info(base, pool, find->tracked_id);
    char name[32];
    if (network != find->network || info != find->identity || !info || !copy_name(base, info, name) || !same_name(name, find->name)) {
        find_stop(base); find->error = 6; return;
    }
    Vec3 position;
    find->source = fetch_position(base, info, find->tracked_id, &position);
    if (find->source) { find->position = position; find->has_position = 1; }
    update_markers(base);
}

static void cursor(Address base, float x, float y) {
    Vec2 position = {x, y};
    FN(base, 0x1e84d, void (*)(Vec2 *))(&position);
}
static void draw_text(Address base, float x, float y, const char *caption) {
    cursor(base, x, y);
    FN(base, 0x46d22, void (*)(const char *, const char *))(text(base, 17), caption);
}
static int button(Address base, float x, float y, float width, const char *caption) {
    cursor(base, x, y);
    float saved_width = FIELD(base, 0x1aa8b8, float);
    FIELD(base, 0x1aa8b8, float) = width + FIELD(base, 0x170738, float);
    int clicked = FN(base, 0x66532, U8 (*)(const char *, const char *, int))(caption, text(base, 0), 0);
    FIELD(base, 0x1aa8b8, float) = saved_width;
    return clicked;
}
static int parse_id(const char *input) {
    if (!input[0]) return -1;
    unsigned value = 0;
    for (unsigned index = 0; index < 8; ++index) {
        if (!input[index]) return value <= 1003 ? (int)value : -1;
        if (input[index] < '0' || input[index] > '9') return -1;
        value = value * 10 + input[index] - '0';
        if (value > 1003) return -1;
    }
    return -1;
}

void find_menu(Address base, float x) {
    FindState *find = state(base);
    float width = FIELD(base, 0x1aa8b8, float) - 16.f;
    if (!find->page) {
        original_misc(x);
        if (button(base, x, 460.f, width, text(base, 1))) find->page = 1;
        return;
    }
    if (FN(base, 0x677ca, U8 (*)(float))(x)) { find->page = 0; return; }
    cursor(base, x + 48.f, 8.f);
    FN(base, 0x1ca05, void (*)(Address))(FIELD(base, 0x1aa9a4, Address));
    FN(base, 0x46d22, void (*)(const char *))(text(base, 1));
    FN(base, 0x1ca6d, void (*)(void))();
    cursor(base, x + 8.f, 85.f);
    Vec2 input_size = {width - 16.f, 34.f};
    int submitted = FN(base, 0x53596, U8 (*)(const char *, const char *, char *, int, Vec2 *, int, Address, Address))
        (text(base, 2), text(base, 3), find->input, 8, &input_size, 0x21, 0, 0);
    float half = (width - 8.f) * .5f;
    int start = button(base, x, 140.f, half, text(base, 1));
    int stop = button(base, x + half + 8.f, 140.f, half, text(base, 4));
    if (start || submitted) {
        int id = parse_id(find->input);
        if (id < 0) find->error = 1;
        else { find->requested_id = id; __atomic_store_n(&find->command, 1, __ATOMIC_RELEASE); }
    }
    if (stop) __atomic_store_n(&find->command, 2, __ATOMIC_RELEASE);
    if (find->error) draw_text(base, x + 8.f, 210.f, text(base, 4 + find->error));
    if (find->active) {
        draw_text(base, x + 8.f, 255.f, find->name);
        unsigned label = find->source == 1 ? 11 : find->source == 2 ? 12 : find->has_position ? 13 : 14;
        draw_text(base, x + 8.f, 285.f, text(base, label));
    }
}
