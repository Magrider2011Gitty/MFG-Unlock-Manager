// Eigene DLSS-5-Stufe (Direct3D 12): nimmt Farbe, Tiefe und Bewegung, lässt ein Modell rechnen und gibt im Fehlerfall das Spielbild weiter.
// Vertrag wie beim DLSS-Aufruf des Feeders: Eingaben liegen als NON_PIXEL_SHADER_RESOURCE, die Ausgabe als UNORDERED_ACCESS, und so bleiben sie.
#pragma once
#include "mfg_nr_rules.hpp"
#include <windows.h>
#include <d3d12.h>

namespace mfg_nr
{
	struct Frame
	{
		ID3D12Resource *color = nullptr, *output = nullptr, *depth = nullptr, *motion = nullptr;
		float mv_scale_x = 1, mv_scale_y = 1;   // Bewegung zeigt vom jetzigen zum vorigen Ort
		bool depth_reversed = false, reset = false, hdr = false;
		uint64_t number = 0;
	};

	// Alles, was vom Modell abhängt, steckt hinter dieser Schnittstelle. mv_scale ist hier schon auf Bildschirmpixel umgerechnet.
	struct Model
	{
		virtual ~Model() = default;
		virtual const char *name() const = 0;
		virtual bool prepare(ID3D12Device *dev, ID3D12GraphicsCommandList *list, Size display, const Settings &s) = 0;   // neue Größe oder anderes Modell
		virtual bool record(ID3D12GraphicsCommandList *list, const Frame &f, const Settings &s) = 0;
	};

	enum class Result
	{
		drawn,      // das Modell hat die Ausgabe geschrieben
		passed,     // nicht gerechnet, die Ausgabe enthält das Spielbild
		untouched,  // nicht gerechnet und nicht kopierbar: Aufrufer behält sein Bild
		crashed     // Absturz beim Aufzeichnen: Befehlsliste wegwerfen, nicht ausführen
	};

	class Stage
	{
	public:
		using LogFn = void (*)(const char *);
		explicit Stage(Model *m, LogFn log = nullptr) : _model(m), _log(log) {}

		Settings settings;
		const char *why() const { return _why; }

		Result run(ID3D12Device *dev, ID3D12GraphicsCommandList *list, Frame f)
		{
			Shape s;
			s.color = size(f.color); s.output = size(f.output); s.depth = size(f.depth); s.motion = size(f.motion);
			s.hdr = f.hdr || (f.color != nullptr && is_float(f.color->GetDesc().Format));
			s.mv_scale_x = f.mv_scale_x; s.mv_scale_y = f.mv_scale_y;
			const Check c = check(s);
			if (c != Check::ok) { _history.drop(); return give_back(list, f, text(c)); }
			if (_model == nullptr) return give_back(list, f, "no model");
			if (_history.given_up()) return give_back(list, f, "switched off after three failures in a row");

			f.reset = _history.reset_for(s.color, f.number, f.reset);
			f.mv_scale_x = motion_scale(s.color.w, s.motion.w, f.mv_scale_x);
			f.mv_scale_y = motion_scale(s.color.h, s.motion.h, f.mv_scale_y);
			const Settings now = clean(settings);
			bool ok = true;
			if (!_prepared || _size.w != s.color.w || _size.h != s.color.h || _preset != now.preset)
			{
				_prepared = false; f.reset = true;
				const int p = guarded(0, dev, list, f, s.color, now);
				if (p < 0) return crash();
				ok = p == 1;
				if (ok) { _prepared = true; _size = s.color; _preset = now.preset; }
			}
			if (ok)
			{
				const int r = guarded(1, dev, list, f, s.color, now);
				if (r < 0) return crash();
				ok = r == 1;
			}
			_history.done(ok);
			if (!ok) return give_back(list, f, "the model refused this frame");
			say("running");
			return Result::drawn;
		}

	private:
		static Size size(ID3D12Resource *r)
		{
			if (r == nullptr) return {};
			const D3D12_RESOURCE_DESC d = r->GetDesc();
			return { static_cast<uint32_t>(d.Width), d.Height };
		}
		static bool is_float(DXGI_FORMAT f) { return f == DXGI_FORMAT_R16G16B16A16_FLOAT || f == DXGI_FORMAT_R32G32B32A32_FLOAT || f == DXGI_FORMAT_R11G11B10_FLOAT; }

		int guarded(int what, ID3D12Device *dev, ID3D12GraphicsCommandList *list, const Frame &f, Size s, const Settings &now)
		{
			__try { return (what == 0 ? _model->prepare(dev, list, s, now) : _model->record(list, f, now)) ? 1 : 0; }
			__except (EXCEPTION_EXECUTE_HANDLER) { return -1; }
		}
		Result crash()
		{
			_model = nullptr;   // nie wieder hineinrufen: seine Sperren können noch zu sein
			say("the model crashed while recording; it stays off");
			return Result::crashed;
		}
		Result give_back(ID3D12GraphicsCommandList *list, const Frame &f, const char *why)
		{
			say(why);
			if (f.color == nullptr || f.output == nullptr) return Result::untouched;
			const D3D12_RESOURCE_DESC a = f.color->GetDesc(), b = f.output->GetDesc();
			if (a.Width != b.Width || a.Height != b.Height || a.Format != b.Format || a.MipLevels != b.MipLevels || a.SampleDesc.Count != b.SampleDesc.Count) return Result::untouched;
			barrier(list, f, false); list->CopyResource(f.output, f.color); barrier(list, f, true);
			return Result::passed;
		}
		static void barrier(ID3D12GraphicsCommandList *list, const Frame &f, bool back)
		{
			D3D12_RESOURCE_BARRIER b[2] = {};
			b[0].Transition = { f.color, D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE, D3D12_RESOURCE_STATE_COPY_SOURCE };
			b[1].Transition = { f.output, D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES, D3D12_RESOURCE_STATE_UNORDERED_ACCESS, D3D12_RESOURCE_STATE_COPY_DEST };
			if (back) for (auto &x : b) { const auto t = x.Transition.StateBefore; x.Transition.StateBefore = x.Transition.StateAfter; x.Transition.StateAfter = t; }
			list->ResourceBarrier(2, b);
		}
		void say(const char *t) { if (t == _why) return; _why = t; if (_log != nullptr) _log(t); }   // jede Lage nur einmal melden

		Model *_model; LogFn _log; const char *_why = ""; History _history;
		bool _prepared = false; Size _size; uint32_t _preset = 0;
	};
}
