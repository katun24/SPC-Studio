#include "lame.h"
#include "spc_interop.h"

#include <stddef.h>

enum
{
    spc_mp3_failed = -1,
    spc_mp3_mono_channel_count = 1,
    spc_mp3_flush_bytes = 7200,
    spc_mp3_frames_per_extra_byte = 4
};

// Opens an encoder for constant-bitrate MP3 of 16-bit points at a rate, in one or two channels, or returns NULL where LAME refuses the settings.
SPC_EXPORT void* spc_mp3_open(int rate_hz, int channel_count, int kilobits_per_second)
{
    lame_global_flags* encoder = lame_init();

    if (encoder == NULL)
    {
        return NULL;
    }

    lame_set_in_samplerate(encoder, rate_hz);
    lame_set_out_samplerate(encoder, rate_hz);
    lame_set_num_channels(encoder, channel_count);
    lame_set_mode(encoder, channel_count == spc_mp3_mono_channel_count ? MONO : JOINT_STEREO);
    lame_set_VBR(encoder, vbr_off);
    lame_set_brate(encoder, kilobits_per_second);

    if (lame_init_params(encoder) < 0)
    {
        lame_close(encoder);
        return NULL;
    }

    return encoder;
}

// The most bytes encoding a count of frames, or the flush after them, can write.
SPC_EXPORT spc_byte_count spc_mp3_encoded_size_limit(int frame_count)
{
    return frame_count + frame_count / spc_mp3_frames_per_extra_byte + spc_mp3_flush_bytes;
}

// Encodes a count of frames of interleaved 16-bit points into a buffer, returning the bytes written or a negative number on failure.
SPC_EXPORT spc_byte_count spc_mp3_encode(void* encoder_handle, short* first_point, int frame_count, unsigned char* out_bytes, spc_byte_count out_size)
{
    lame_global_flags* encoder = (lame_global_flags*)encoder_handle;

    if (encoder == NULL || first_point == NULL || out_bytes == NULL)
    {
        return spc_mp3_failed;
    }

    if (lame_get_num_channels(encoder) == spc_mp3_mono_channel_count)
    {
        return lame_encode_buffer(encoder, first_point, first_point, frame_count, out_bytes, out_size);
    }

    return lame_encode_buffer_interleaved(encoder, first_point, frame_count, out_bytes, out_size);
}

// Encodes what the encoder still holds, padding its last frame, returning the bytes written or a negative number on failure.
SPC_EXPORT spc_byte_count spc_mp3_flush(void* encoder_handle, unsigned char* out_bytes, spc_byte_count out_size)
{
    lame_global_flags* encoder = (lame_global_flags*)encoder_handle;

    if (encoder == NULL || out_bytes == NULL)
    {
        return spc_mp3_failed;
    }

    return lame_encode_flush(encoder, out_bytes, out_size);
}

// Copies the finished tag frame, which goes over the placeholder frame the encoding began with, into a buffer once the encoder is flushed, returning the
// bytes copied or a negative number where it does not fit.
SPC_EXPORT spc_byte_count spc_mp3_tag_frame(void* encoder_handle, unsigned char* out_bytes, spc_byte_count out_size)
{
    lame_global_flags* encoder = (lame_global_flags*)encoder_handle;
    size_t tag_frame_size;

    if (encoder == NULL || out_bytes == NULL || out_size < 0)
    {
        return spc_mp3_failed;
    }

    tag_frame_size = lame_get_lametag_frame(encoder, out_bytes, (size_t)out_size);
    if (tag_frame_size > (size_t)out_size)
    {
        return spc_mp3_failed;
    }

    return (spc_byte_count)tag_frame_size;
}

// Frees an encoder.
SPC_EXPORT void spc_mp3_close(void* encoder_handle)
{
    if (encoder_handle == NULL)
    {
        return;
    }

    lame_close((lame_global_flags*)encoder_handle);
}
