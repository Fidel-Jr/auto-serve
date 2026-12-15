window.autoServeCharts = (function () {
    const instances = {};

    const FONT_FAMILY = "'Segoe UI', system-ui, -apple-system, sans-serif";
    const NAVY = '#0F2942';
    const ORANGE = '#E86A24';
    const SLATE_TEXT = '#64748B';
    const GRID_COLOR = '#E2E8F0';

    function destroyChart(canvasId) {
        if (instances[canvasId]) {
            instances[canvasId].destroy();
            delete instances[canvasId];
        }
    }

    function formatPesoShort(value) {
        if (value === 0) return '₱0';
        if (Math.abs(value) >= 1000) {
            const k = value / 1000;
            return '₱' + (Number.isInteger(k) ? k : k.toFixed(1)) + 'k';
        }
        return '₱' + value.toLocaleString();
    }

    function render(canvasId, config) {
        const canvas = document.getElementById(canvasId);
        if (!canvas || typeof Chart === 'undefined') {
            return;
        }
        destroyChart(canvasId);
        const ctx = canvas.getContext('2d');
        instances[canvasId] = new Chart(ctx, config);
    }

    return {
        renderLine: function (canvasId, labels, datasets) {
            const palette = [NAVY, ORANGE, '#2563EB', '#16A34A'];
            const styledDatasets = (datasets || []).map((ds, idx) => ({
                ...ds,
                backgroundColor: palette[idx % palette.length],
                borderColor: 'transparent',
                borderWidth: 0,
                borderRadius: 6,
                borderSkipped: false,
                maxBarThickness: 36
            }));

            render(canvasId, {
                type: 'bar',
                data: { labels: labels, datasets: styledDatasets },
                options: {
                    responsive: true,
                    maintainAspectRatio: false,
                    interaction: { mode: 'index', intersect: false },
                    plugins: {
                        legend: {
                            position: 'top',
                            align: 'end',
                            labels: {
                                usePointStyle: true,
                                pointStyle: 'rectRounded',
                                boxWidth: 10,
                                boxHeight: 10,
                                color: '#334155',
                                font: { family: FONT_FAMILY, size: 12, weight: '600' }
                            }
                        },
                        tooltip: {
                            backgroundColor: '#0F172A',
                            padding: 10,
                            cornerRadius: 8,
                            callbacks: {
                                label: function (ctx) {
                                    const val = ctx.parsed.y ?? 0;
                                    return ` ${ctx.dataset.label}: ₱${val.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
                                }
                            }
                        }
                    },
                    scales: {
                        x: {
                            stacked: true,
                            grid: { display: false },
                            border: { display: false },
                            ticks: { color: SLATE_TEXT, font: { family: FONT_FAMILY, size: 11 } }
                        },
                        y: {
                            stacked: true,
                            beginAtZero: true,
                            border: { display: false, dash: [4, 4] },
                            grid: { color: GRID_COLOR },
                            ticks: {
                                color: SLATE_TEXT,
                                font: { family: FONT_FAMILY, size: 11 },
                                callback: formatPesoShort
                            }
                        }
                    }
                }
            });
        },
        renderDoughnut: function (canvasId, labels, data, colors) {
            const defaultColors = [NAVY, ORANGE, '#2563EB', '#16A34A', '#94A3B8'];
            const bgColors = (colors && colors.length >= 2) ? [NAVY, ORANGE, ...colors.slice(2)] : defaultColors;

            render(canvasId, {
                type: 'doughnut',
                data: {
                    labels: labels,
                    datasets: [{
                        data: data,
                        backgroundColor: bgColors,
                        borderWidth: 0,
                        hoverOffset: 4
                    }]
                },
                options: {
                    responsive: true,
                    maintainAspectRatio: false,
                    cutout: '68%',
                    plugins: {
                        legend: {
                            position: 'right',
                            labels: {
                                usePointStyle: true,
                                pointStyle: 'rectRounded',
                                boxWidth: 10,
                                boxHeight: 10,
                                padding: 14,
                                color: '#334155',
                                font: { family: FONT_FAMILY, size: 12, weight: '600' }
                            }
                        },
                        tooltip: {
                            backgroundColor: '#0F172A',
                            padding: 10,
                            cornerRadius: 8,
                            callbacks: {
                                label: function (ctx) {
                                    const val = ctx.parsed ?? 0;
                                    return ` ${ctx.label}: ₱${val.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
                                }
                            }
                        }
                    }
                }
            });
        },
        renderBar: function (canvasId, labels, datasets, horizontal) {
            const palette = [NAVY, ORANGE, '#2563EB', '#16A34A'];
            const styledDatasets = (datasets || []).map((ds, idx) => ({
                ...ds,
                backgroundColor: ds.backgroundColor || palette[idx % palette.length],
                borderWidth: 0,
                borderRadius: 999,
                borderSkipped: false,
                barThickness: horizontal ? 12 : undefined,
                maxBarThickness: 28
            }));

            render(canvasId, {
                type: 'bar',
                data: { labels: labels, datasets: styledDatasets },
                options: {
                    indexAxis: horizontal ? 'y' : 'x',
                    responsive: true,
                    maintainAspectRatio: false,
                    plugins: {
                        legend: {
                            display: styledDatasets.length > 1,
                            position: 'top',
                            align: 'end',
                            labels: {
                                usePointStyle: true,
                                pointStyle: 'rectRounded',
                                boxWidth: 10,
                                color: '#334155',
                                font: { family: FONT_FAMILY, size: 12, weight: '600' }
                            }
                        },
                        tooltip: {
                            backgroundColor: '#0F172A',
                            padding: 10,
                            cornerRadius: 8
                        }
                    },
                    scales: {
                        x: {
                            beginAtZero: true,
                            border: { display: false },
                            grid: { display: !horizontal ? false : true, color: GRID_COLOR },
                            ticks: { color: SLATE_TEXT, font: { family: FONT_FAMILY, size: 11 } }
                        },
                        y: {
                            beginAtZero: true,
                            border: { display: false },
                            grid: { display: horizontal ? false : true, color: GRID_COLOR },
                            ticks: { color: '#334155', font: { family: FONT_FAMILY, size: 11, weight: '500' } }
                        }
                    }
                }
            });
        },
        destroyAll: function () {
            Object.keys(instances).forEach(destroyChart);
        }
    };
})();
